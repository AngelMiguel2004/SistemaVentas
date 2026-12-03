namespace SistemaVentas;

public record SaleResult(long Id, string Numero, string Ncf, string AvisoNcf);

/// <summary>Reglas de negocio de ventas: registrar (descuenta stock, asigna NCF, liga a la caja) y anular.</summary>
public static class SalesService
{
    public static SaleResult Register(IReadOnlyList<CartLine> cart, long clienteId, string metodoPago,
        decimal descuentoGeneralPct, decimal itbisPct, decimal recibido, string tipoNcf = null, long? cajaId = null)
    {
        if (cart.Count == 0) throw new InvalidOperationException("La venta no tiene productos.");
        if (AppSettings.Flag("requerir_caja", true) && cajaId == null)
            throw new InvalidOperationException("Debe abrir la caja antes de registrar ventas.");

        var t = TaxCalculator.Calculate(cart, descuentoGeneralPct, itbisPct);
        if (metodoPago != "Efectivo") recibido = t.Total;
        if (recibido < t.Total) throw new InvalidOperationException("El monto recibido es menor que el total.");

        bool usarNcf = NcfService.Enabled && !string.IsNullOrEmpty(tipoNcf);
        if (usarNcf) NcfService.ValidateClient(tipoNcf, clienteId);
        string prefijo = AppSettings.Get("prefijo_factura", "FAC-");

        long ventaId = 0;
        string numero = "", ncf = null, vence = null;
        Db.Tx((c, tx) =>
        {
            if (usarNcf) ncf = NcfService.Next(c, tx, tipoNcf, out vence);
            ventaId = Db.Insert(c, tx, """
                INSERT INTO ventas(fecha, cliente_id, usuario_id, subtotal, descuento, itbis, total, descuento_global_pct,
                                   itbis_pct, metodo_pago, recibido, cambio, ncf, tipo_ncf, ncf_vence, caja_id)
                VALUES(@f,@c,@u,@s,@d,@i,@t,@dg,@ip,@m,@r,@cb,@ncf,@tn,@nv,@caja)
                """,
                "@f", DateTime.Now, "@c", clienteId, "@u", Session.UserId, "@s", t.Subtotal, "@d", t.Descuento,
                "@i", t.Itbis, "@t", t.Total, "@dg", descuentoGeneralPct, "@ip", itbisPct, "@m", metodoPago,
                "@r", recibido, "@cb", recibido - t.Total, "@ncf", ncf, "@tn", usarNcf ? tipoNcf : null, "@nv", vence, "@caja", cajaId);
            numero = prefijo + ventaId.ToString("D8");
            Db.Exec(c, tx, "UPDATE ventas SET numero=@n WHERE id=@id", "@n", numero, "@id", ventaId);

            foreach (var l in cart)
            {
                Db.Exec(c, tx, """
                    INSERT INTO venta_detalle(venta_id, producto_id, descripcion, cantidad, precio, costo,
                                              descuento_pct, descuento, itbis, total)
                    VALUES(@v,@p,@n,@q,@pr,@co,@dp,@d,@i,@t)
                    """,
                    "@v", ventaId, "@p", l.ProductoId, "@n", l.Nombre, "@q", l.Cantidad, "@pr", l.Precio, "@co", l.Costo,
                    "@dp", l.DescuentoPct, "@d", l.DescuentoTotal, "@i", l.Itbis, "@t", l.Total);
                Inventory.Move(c, tx, l.ProductoId, -l.Cantidad, "Salida", "Venta " + numero);
            }
            Audit.Log(c, tx, "Venta registrada", $"{numero}{(ncf != null ? " · NCF " + ncf : "")} · {metodoPago} · {Fmt.Money(t.Total)}");
        });

        return new SaleResult(ventaId, numero, ncf, usarNcf ? NcfService.LowStockWarning(tipoNcf) : null);
    }

    public static void Cancel(long ventaId, string motivo)
    {
        Db.Tx((c, tx) =>
        {
            var dt = Db.Query(c, tx, "SELECT numero, estado, total FROM ventas WHERE id=@id", "@id", ventaId);
            if (dt.Rows.Count == 0) throw new InvalidOperationException("Venta no encontrada.");
            if ((string)dt.Rows[0]["estado"] == "Anulada") throw new InvalidOperationException("La venta ya fue anulada.");
            var numero = (string)dt.Rows[0]["numero"];
            Db.Exec(c, tx, "UPDATE ventas SET estado='Anulada', anulada_por=@u, fecha_anulacion=@f, motivo_anulacion=@m WHERE id=@id",
                "@u", Session.UserId, "@f", DateTime.Now, "@m", motivo, "@id", ventaId);
            foreach (DataRow d in Db.Query(c, tx, "SELECT producto_id, cantidad FROM venta_detalle WHERE venta_id=@id", "@id", ventaId).Rows)
                Inventory.Move(c, tx, (long)d["producto_id"], Convert.ToInt32(d["cantidad"]), "Entrada", "Anulación " + numero);
            Audit.Log(c, tx, "Venta anulada", $"{numero} · {Fmt.Money(Convert.ToDecimal(dt.Rows[0]["total"]))} · Motivo: {motivo}");
        });
    }
}

/// <summary>Comprobantes fiscales (NCF) de la DGII: secuencias, vencimiento y validaciones.</summary>
public static class NcfService
{
    public static bool Enabled => AppSettings.Flag("usar_ncf", true);

    public static DataTable Active() => Db.Query("""
        SELECT tipo, tipo || ' · ' || descripcion AS nombre FROM ncf_secuencias WHERE activo=1 ORDER BY tipo='B02' DESC, tipo
        """);

    public static string Description(string tipo)
        => tipo == null ? null : Convert.ToString(Db.Scalar("SELECT descripcion FROM ncf_secuencias WHERE tipo=@t", "@t", tipo));

    /// <summary>B01 / B14 / B15 exigen un cliente identificado con RNC o cédula.</summary>
    public static void ValidateClient(string tipo, long clienteId)
    {
        var req = Db.Scalar("SELECT requiere_rnc FROM ncf_secuencias WHERE tipo=@t", "@t", tipo);
        if (req == null) throw new InvalidOperationException($"El tipo de comprobante {tipo} no existe.");
        if (Convert.ToInt64(req) == 0) return;
        var doc = Convert.ToString(Db.Scalar("SELECT IFNULL(documento,'') FROM clientes WHERE id=@id", "@id", clienteId));
        var digits = new string(doc.Where(char.IsDigit).ToArray());
        if (clienteId == 1 || (digits.Length != 9 && digits.Length != 11))
            throw new InvalidOperationException(
                $"El comprobante {tipo} ({Description(tipo)}) requiere un cliente con RNC (9 dígitos) o cédula (11 dígitos) válidos.");
    }

    /// <summary>Toma el siguiente NCF de la secuencia dentro de la transacción de la venta.</summary>
    public static string Next(SqliteConnection c, SqliteTransaction tx, string tipo, out string vence)
    {
        var dt = Db.Query(c, tx, "SELECT siguiente, hasta, vencimiento, activo FROM ncf_secuencias WHERE tipo=@t", "@t", tipo);
        if (dt.Rows.Count == 0) throw new InvalidOperationException($"No hay secuencia configurada para {tipo}.");
        var r = dt.Rows[0];
        if (Convert.ToInt64(r["activo"]) == 0) throw new InvalidOperationException($"El comprobante {tipo} está desactivado.");
        long sig = Convert.ToInt64(r["siguiente"]), hasta = Convert.ToInt64(r["hasta"]);
        vence = Convert.ToString(r["vencimiento"]);
        if (sig > hasta)
            throw new InvalidOperationException($"Se agotó la secuencia de NCF {tipo} (hasta {hasta}). Solicite una nueva a la DGII y actualícela en Configuración.");
        if (DateTime.TryParse(vence, CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) && v.Date < DateTime.Today)
            throw new InvalidOperationException($"La secuencia de NCF {tipo} venció el {v:dd/MM/yyyy}. Actualícela en Configuración.");
        Db.Exec(c, tx, "UPDATE ncf_secuencias SET siguiente=siguiente+1 WHERE tipo=@t", "@t", tipo);
        return tipo + sig.ToString("D8");
    }

    public static string LowStockWarning(string tipo)
    {
        var dt = Db.Query("SELECT siguiente, hasta, vencimiento FROM ncf_secuencias WHERE tipo=@t", "@t", tipo);
        if (dt.Rows.Count == 0) return null;
        long restantes = Convert.ToInt64(dt.Rows[0]["hasta"]) - Convert.ToInt64(dt.Rows[0]["siguiente"]) + 1;
        if (restantes <= 20) return $"Quedan {Math.Max(restantes, 0)} comprobantes {tipo} disponibles.";
        if (DateTime.TryParse(Convert.ToString(dt.Rows[0]["vencimiento"]), CultureInfo.InvariantCulture, DateTimeStyles.None, out var v)
            && (v - DateTime.Today).TotalDays <= 30)
            return $"La secuencia {tipo} vence el {v:dd/MM/yyyy}.";
        return null;
    }
}

public class CashSummary
{
    public long CajaId { get; set; }
    public string Usuario { get; set; } = "";
    public DateTime Apertura { get; set; }
    public decimal Fondo { get; set; }
    public decimal VentasEfectivo { get; set; }
    public decimal VentasTarjeta { get; set; }
    public decimal VentasTransferencia { get; set; }
    public decimal Ingresos { get; set; }
    public decimal Retiros { get; set; }
    public int Facturas { get; set; }
    public int Anuladas { get; set; }
    public decimal Itbis { get; set; }
    public decimal TotalVentas => VentasEfectivo + VentasTarjeta + VentasTransferencia;
    public decimal EfectivoEsperado => Fondo + VentasEfectivo + Ingresos - Retiros;
}

/// <summary>Caja: apertura con fondo, entradas/salidas de efectivo y cierre con cuadre.</summary>
public static class CashService
{
    /// <summary>Se dispara cuando se abre o cierra una caja (para actualizar la barra de estado).</summary>
    public static event Action Changed;

    public static long? CurrentId(long userId)
    {
        var v = Db.Scalar("SELECT id FROM cajas WHERE usuario_id=@u AND estado='Abierta' ORDER BY id DESC LIMIT 1", "@u", userId);
        return v == null ? null : Convert.ToInt64(v);
    }

    public static long Open(decimal fondo, string notas = "")
    {
        if (fondo < 0) throw new InvalidOperationException("El fondo no puede ser negativo.");
        if (CurrentId(Session.UserId) != null) throw new InvalidOperationException("Ya tiene una caja abierta.");
        long id = 0;
        Db.Tx((c, tx) =>
        {
            id = Db.Insert(c, tx, "INSERT INTO cajas(usuario_id, apertura, fondo, notas) VALUES(@u,@f,@fo,@n)",
                "@u", Session.UserId, "@f", DateTime.Now, "@fo", fondo, "@n", notas);
            Audit.Log(c, tx, "Apertura de caja", $"Caja #{id} · Fondo {Fmt.Money(fondo)}");
        });
        Changed?.Invoke();
        return id;
    }

    public static void Movement(long cajaId, string tipo, decimal monto, string motivo)
    {
        if (monto <= 0) throw new InvalidOperationException("El monto debe ser mayor que cero.");
        if (tipo == "Retiro" && monto > Summary(cajaId).EfectivoEsperado)
            throw new InvalidOperationException("No hay suficiente efectivo en caja para ese retiro.");
        Db.Tx((c, tx) =>
        {
            Db.Exec(c, tx, "INSERT INTO caja_movimientos(caja_id, fecha, tipo, monto, motivo, usuario_id) VALUES(@c,@f,@t,@m,@mo,@u)",
                "@c", cajaId, "@f", DateTime.Now, "@t", tipo, "@m", monto, "@mo", motivo, "@u", Session.UserId);
            Audit.Log(c, tx, tipo == "Retiro" ? "Retiro de efectivo" : "Ingreso de efectivo", $"Caja #{cajaId} · {Fmt.Money(monto)} · {motivo}");
        });
    }

    public static CashSummary Summary(long cajaId)
    {
        var h = Db.Query("SELECT c.*, u.nombre AS usuario FROM cajas c JOIN usuarios u ON u.id=c.usuario_id WHERE c.id=@id", "@id", cajaId).Rows[0];
        var s = new CashSummary
        {
            CajaId = cajaId,
            Usuario = (string)h["usuario"],
            Apertura = DateTime.Parse((string)h["apertura"], CultureInfo.InvariantCulture),
            Fondo = Convert.ToDecimal(h["fondo"]),
        };
        foreach (DataRow r in Db.Query("""
            SELECT metodo_pago, COUNT(*) AS n, SUM(total) AS t, SUM(itbis) AS i FROM ventas
            WHERE caja_id=@c AND estado='Completada' GROUP BY metodo_pago
            """, "@c", cajaId).Rows)
        {
            var t = Convert.ToDecimal(r["t"]);
            switch ((string)r["metodo_pago"])
            {
                case "Efectivo": s.VentasEfectivo = t; break;
                case "Tarjeta": s.VentasTarjeta = t; break;
                default: s.VentasTransferencia += t; break;
            }
            s.Facturas += Convert.ToInt32(r["n"]);
            s.Itbis += Convert.ToDecimal(r["i"]);
        }
        s.Anuladas = Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM ventas WHERE caja_id=@c AND estado='Anulada'", "@c", cajaId));
        s.Ingresos = Db.Dec("SELECT IFNULL(SUM(monto),0) FROM caja_movimientos WHERE caja_id=@c AND tipo='Ingreso'", "@c", cajaId);
        s.Retiros = Db.Dec("SELECT IFNULL(SUM(monto),0) FROM caja_movimientos WHERE caja_id=@c AND tipo='Retiro'", "@c", cajaId);
        return s;
    }

    public static decimal Close(long cajaId, decimal contado, string notas)
    {
        var s = Summary(cajaId);
        decimal diferencia = contado - s.EfectivoEsperado;
        Db.Tx((c, tx) =>
        {
            var estado = (string)Db.Scalar(c, tx, "SELECT estado FROM cajas WHERE id=@id", "@id", cajaId);
            if (estado != "Abierta") throw new InvalidOperationException("La caja ya está cerrada.");
            Db.Exec(c, tx, """
                UPDATE cajas SET cierre=@f, efectivo_esperado=@e, efectivo_contado=@c, diferencia=@d, total_ventas=@t,
                                 notas=TRIM(IFNULL(notas,'') || ' ' || @n), estado='Cerrada' WHERE id=@id
                """, "@f", DateTime.Now, "@e", s.EfectivoEsperado, "@c", contado, "@d", diferencia, "@t", s.TotalVentas, "@n", notas, "@id", cajaId);
            Audit.Log(c, tx, "Cierre de caja", $"Caja #{cajaId} · Esperado {Fmt.Money(s.EfectivoEsperado)} · Contado {Fmt.Money(contado)} · Diferencia {Fmt.Money(diferencia)}");
        });
        Changed?.Invoke();
        return diferencia;
    }
}
