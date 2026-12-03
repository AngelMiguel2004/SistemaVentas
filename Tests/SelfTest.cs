namespace SistemaVentas;

/// <summary>
/// Prueba automática de extremo a extremo sobre una base de datos temporal.
/// Uso: SistemaVentas.exe --selftest &lt;carpeta&gt;   (escribe selftest.log, PDFs y capturas PNG)
/// </summary>
public static class SelfTest
{
    static readonly List<string> Log = new();
    static int _fails;

    static void Check(string name, bool ok, string detail = "")
    {
        Log.Add($"{(ok ? "PASS" : "FAIL")}  {name}{(detail != "" ? "  →  " + detail : "")}");
        if (!ok) _fails++;
    }

    static void Expect(string name, Action a)
    {
        try { a(); Check(name, false, "no lanzó excepción"); }
        catch (Exception ex) { Check(name, true, ex.Message); }
    }

    static int Stock(long id) => Convert.ToInt32(Db.Scalar("SELECT stock FROM productos WHERE id=@id", "@id", id));
    static long NcfNext(string t) => Convert.ToInt64(Db.Scalar("SELECT siguiente FROM ncf_secuencias WHERE tipo=@t", "@t", t));

    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "selftest.db*")) File.Delete(f);

        try
        {
            Database.Initialize(Path.Combine(dir, "selftest.db"));
            Database.Initialize(Path.Combine(dir, "selftest.db")); // idempotente: migraciones repetidas no fallan
            Check("Base de datos creada y migraciones idempotentes", Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM productos")) == 8);
            Check("Secuencias NCF cargadas", Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM ncf_secuencias")) == 4);

            // ---- Autenticación, roles y seguridad ----
            Check("Login con contraseña incorrecta rechazado", Auth.Login("admin", "xxx") != null);
            Check("Login cajero", Auth.Login("cajero", "cajero123") == null);
            Check("Cajero debe cambiar contraseña inicial", Session.MustChangePassword);
            Check("Cajero puede vender y manejar caja", Session.Can("ventas") && Session.Can("caja"));
            Check("Cajero NO administra ni audita", !Session.Can("usuarios") && !Session.Can("auditoria") && !Session.Can("anular_ventas"));
            Check("Política: rechaza contraseña sin números", Auth.ChangePassword(Session.UserId, "cajero123", "solotexto") != null);
            Check("Política: rechaza contraseña corta", Auth.ChangePassword(Session.UserId, "cajero123", "a1") != null);
            Check("Cambio de contraseña válido", Auth.ChangePassword(Session.UserId, "cajero123", "Caja2026") == null);
            Session.End();
            Check("Nueva contraseña funciona y ya no exige cambio", Auth.Login("cajero", "Caja2026") == null && !Session.MustChangePassword);
            Session.End();
            Check("Login admin (mayúsculas en usuario)", Auth.Login("ADMIN", "admin123") == null);
            Check("Admin tiene todos los permisos", Permisos.Todos.All(p => Session.Can(p.Clave)));

            // ---- Cálculo de ITBIS y descuentos ----
            var lines = new List<CartLine>
            {
                new() { Cantidad = 2, Precio = 100m, DescuentoPct = 10, AplicaItbis = true },
                new() { Cantidad = 1, Precio = 185m, AplicaItbis = false },
            };
            var t = TaxCalculator.Calculate(lines, 0, 18);
            Check("ITBIS 18% solo gravados = 32.40, total 397.40", t.Itbis == 32.40m && t.Total == 397.40m, $"{t.Itbis} / {t.Total}");
            var t2 = TaxCalculator.Calculate(lines, 5, 18);
            Check("Desc. general 5%: ITBIS 30.78, total 377.53", t2.Itbis == 30.78m && t2.Total == 377.53m, $"{t2.Itbis} / {t2.Total}");

            // ---- Caja ----
            var agua = Db.Query("SELECT * FROM productos WHERE codigo='750100'").Rows[0];
            var arroz = Db.Query("SELECT * FROM productos WHERE codigo='750200'").Rows[0];
            long aguaId = (long)agua["id"], arrozId = (long)arroz["id"];
            int stockAgua = Stock(aguaId), stockArroz = Stock(arrozId);
            List<CartLine> Cart() => new()
            {
                new() { ProductoId = aguaId, Codigo = "750100", Nombre = (string)agua["nombre"], Cantidad = 3, Precio = 20, Costo = 12, AplicaItbis = true },
                new() { ProductoId = arrozId, Codigo = "750200", Nombre = (string)arroz["nombre"], Cantidad = 1, Precio = 185, Costo = 140, AplicaItbis = false },
            };

            Expect("No se puede vender con la caja cerrada", () => SalesService.Register(Cart(), 1, "Efectivo", 0, 18, 500, "B02", null));
            long caja = CashService.Open(1000);
            Check("Caja abierta", CashService.CurrentId(Session.UserId) == caja);
            Expect("No se pueden abrir dos cajas a la vez", () => CashService.Open(50));

            // ---- Ventas con NCF ----
            var v1 = SalesService.Register(Cart(), 1, "Efectivo", 0, 18, 500, "B02", caja);
            Check("Venta de consumo con NCF B02", v1.Ncf == "B0200000001" && v1.Numero == "FAC-00000001", $"{v1.Numero} / {v1.Ncf}");
            Check("Stock descontado", Stock(aguaId) == stockAgua - 3 && Stock(arrozId) == stockArroz - 1);
            var vr = Db.Query("SELECT total, cambio FROM ventas WHERE id=@id", "@id", v1.Id).Rows[0];
            Check("Total 255.80 y cambio 244.20", Convert.ToDecimal(vr["total"]) == 255.80m && Convert.ToDecimal(vr["cambio"]) == 244.20m);

            Expect("Crédito fiscal B01 exige cliente con RNC", () => SalesService.Register(Cart(), 1, "Tarjeta", 0, 18, 0, "B01", caja));
            var v2 = SalesService.Register(Cart(), 3, "Tarjeta", 0, 18, 0, "B01", caja);
            Check("Venta con crédito fiscal B01 a cliente con RNC", v2.Ncf == "B0100000001", v2.Ncf);

            int antes = Stock(aguaId);
            long ncfAntes = NcfNext("B02");
            var excesivo = new List<CartLine>
            {
                new() { ProductoId = arrozId, Nombre = "Arroz", Cantidad = 1, Precio = 185 },
                new() { ProductoId = aguaId, Nombre = "Agua", Cantidad = 99999, Precio = 20 },
            };
            Expect("Venta sin stock suficiente rechazada", () => SalesService.Register(excesivo, 1, "Tarjeta", 0, 18, 0, "B02", caja));
            Check("Rollback: stock intacto y NCF no consumido", Stock(aguaId) == antes && NcfNext("B02") == ncfAntes);
            Expect("Pago en efectivo insuficiente rechazado", () => SalesService.Register(Cart(), 1, "Efectivo", 0, 18, 10, "B02", caja));

            Db.Exec("UPDATE ncf_secuencias SET vencimiento='2020-01-01' WHERE tipo='B02'");
            Expect("Secuencia NCF vencida bloquea la venta", () => SalesService.Register(Cart(), 1, "Tarjeta", 0, 18, 0, "B02", caja));
            Db.Exec("UPDATE ncf_secuencias SET vencimiento=@v, hasta=siguiente WHERE tipo='B02'", "@v", DateTime.Today.AddYears(1).ToString("yyyy-MM-dd"));
            var vLast = SalesService.Register(Cart(), 1, "Tarjeta", 0, 18, 0, "B02", caja);
            Check("Aviso al quedar pocos NCF", vLast.AvisoNcf != null, vLast.AvisoNcf ?? "");
            Expect("Secuencia NCF agotada bloquea la venta", () => SalesService.Register(Cart(), 1, "Tarjeta", 0, 18, 0, "B02", caja));
            Db.Exec("UPDATE ncf_secuencias SET hasta=5000 WHERE tipo='B02'");

            // ---- Anulación ----
            SalesService.Cancel(vLast.Id, "Prueba de anulación");
            Expect("No se puede anular dos veces", () => SalesService.Cancel(vLast.Id, "otra vez"));

            // ---- Movimientos y cierre de caja ----
            Expect("Retiro mayor que el efectivo rechazado", () => CashService.Movement(caja, "Retiro", 999_999, "prueba"));
            CashService.Movement(caja, "Ingreso", 200, "Cambio adicional");
            CashService.Movement(caja, "Retiro", 100, "Pago de mensajería");
            var sum = CashService.Summary(caja);
            // fondo 1000 + efectivo 255.80 + 200 − 100
            Check("Efectivo esperado = 1,355.80", sum.EfectivoEsperado == 1355.80m, sum.EfectivoEsperado.ToString());
            Check("Ventas por tarjeta en la caja (anulada excluida)", sum.VentasTarjeta == 255.80m, sum.VentasTarjeta.ToString());
            var dif = CashService.Close(caja, 1350m, "Faltan 5.80");
            Check("Cierre con faltante de 5.80", dif == -5.80m, dif.ToString());
            Check("Caja cerrada", CashService.CurrentId(Session.UserId) == null);
            var cierrePdf = CashPdf.Generate(caja, dir);
            Check("Reporte de cierre PDF", File.Exists(cierrePdf));

            // ---- Auditoría ----
            var acciones = Db.Query("SELECT DISTINCT accion FROM auditoria").Rows.Cast<DataRow>().Select(r => (string)r[0]).ToHashSet();
            foreach (var a in new[] { "Inicio de sesión", "Intento de acceso fallido", "Cambio de contraseña", "Apertura de caja", "Venta registrada", "Venta anulada", "Retiro de efectivo", "Cierre de caja" })
                Check($"Bitácora registra \"{a}\"", acciones.Contains(a));

            // ---- PDFs ----
            var pdf = InvoicePdf.Generate(v2.Id, dir, Path.Combine(dir, "factura_carta.png"), "Carta");
            Check("Factura carta con NCF generada", File.Exists(pdf) && new FileInfo(pdf).Length > 2000);
            InvoicePdf.Generate(v1.Id, dir, Path.Combine(dir, "factura_ticket.png"), "Ticket 80 mm");
            Check("Ticket 80 mm generado", File.Exists(Path.Combine(dir, "factura_ticket.png")));

            // ---- Reportes ----
            foreach (var r in ReportsView.Reports)
            {
                try
                {
                    var dt = Db.Query(r.Sql, "@d1", Fmt.DayStart(DateTime.Today.AddDays(-30)), "@d2", Fmt.DayEnd(DateTime.Today));
                    Check($"Reporte \"{r.Name}\"", true, $"{dt.Rows.Count} filas");
                }
                catch (Exception ex) { Check($"Reporte \"{r.Name}\"", false, ex.Message); }
            }
            var rep = Db.Query(ReportsView.Reports[0].Sql, "@d1", Fmt.DayStart(DateTime.Today), "@d2", Fmt.DayEnd(DateTime.Today));
            ReportPdf.Generate(ReportsView.Reports[0].Name, "Hoy", rep, Path.Combine(dir, "reporte.pdf"));
            Check("Reporte PDF generado", File.Exists(Path.Combine(dir, "reporte.pdf")));

            var bk = Path.Combine(dir, "respaldo.db");
            Database.Backup(bk);
            Check("Respaldo de base de datos", File.Exists(bk) && new FileInfo(bk).Length > 10_000);

            // Dejar una caja abierta para que las pantallas muestren datos
            var caja2 = CashService.Open(2000);
            SalesService.Register(Cart(), 2, "Efectivo", 5, 18, 1000, "B02", caja2);

            // ---- Pantallas en tema claro y oscuro ----
            foreach (var dark in new[] { false, true })
            {
                Theme.Apply(dark);
                var suffix = dark ? "_oscuro" : "";
                Screens(dir, suffix);
            }
            Theme.Apply(false);
        }
        catch (Exception ex)
        {
            Check("Excepción no controlada", false, ex.ToString());
        }

        Log.Add($"\n{Log.Count(l => l.StartsWith("PASS"))} correctas, {_fails} fallidas");
        File.WriteAllLines(Path.Combine(dir, "selftest.log"), Log);
        return _fails;
    }

    static void Capture(Form f, string path)
    {
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(path);
    }

    static void Screens(string dir, string suffix)
    {
        using (var main = new MainForm())
        {
            main.WindowState = FormWindowState.Normal;
            main.StartPosition = FormStartPosition.Manual;
            main.Location = new Point(0, 0);
            main.Size = new Size(1280, 672); // pantalla 1920x1080 al 150 %
            main.Show();
            Application.DoEvents();
            foreach (var key in main.ModuleKeys.ToList())
            {
                try
                {
                    main.Navigate(key, force: true);
                    Application.DoEvents();
                    if (key == "ventas") FillCart(main.CurrentView);
                    Capture(main, Path.Combine(dir, $"pantalla_{key}{suffix}.png"));
                    Check($"Pantalla \"{key}\"{suffix} abre sin errores", true);
                }
                catch (Exception ex) { Check($"Pantalla \"{key}\"{suffix} abre sin errores", false, ex.Message); }
            }
            main.Navigate("dashboard", force: true);
            main.Close();
        }
        using (var login = new LoginForm())
        {
            login.StartPosition = FormStartPosition.Manual;
            login.Location = new Point(0, 0);
            login.Show();
            Application.DoEvents();
            Capture(login, Path.Combine(dir, $"pantalla_login{suffix}.png"));
            login.Close();
        }
    }

    /// <summary>Agrega productos al carrito del punto de venta (como si el cajero los escaneara).</summary>
    static void FillCart(Control view)
    {
        const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var t = view.GetType();
        var combo = (ComboBox)t.GetField("_producto", bf).GetValue(view);
        var cant = (NumericUpDown)t.GetField("_cant", bf).GetValue(view);
        var desc = (NumericUpDown)t.GetField("_desc", bf).GetValue(view);
        var add = t.GetMethod("AddFromInput", bf);
        foreach (var (code, qty, pct) in new[] { ("750101", 2, 0m), ("750200", 1, 0m), ("750300", 1, 10m) })
        {
            combo.Text = code; cant.Value = qty; desc.Value = pct;
            add.Invoke(view, null);
        }
        ((NumericUpDown)t.GetField("_recibido", bf).GetValue(view)).Value = 1000;
        var lines = (List<CartLine>)t.GetField("_cart", bf).GetValue(view);
        Check("POS: productos agregados al carrito por código", lines.Count == 3);
        Application.DoEvents();
    }
}
