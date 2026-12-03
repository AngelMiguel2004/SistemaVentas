namespace SistemaVentas;

public class ReportsView : ViewBase
{
    internal record Report(string Name, string Sql, bool UsesDates = true);

    internal static readonly Report[] Reports =
    {
        new("Ventas por día (con ITBIS)", """
            SELECT substr(fecha,1,10) AS "Fecha", COUNT(*) AS "Facturas", SUM(subtotal) AS "Subtotal",
                   SUM(descuento) AS "Descuentos", SUM(itbis) AS "ITBIS", SUM(total) AS "Total"
            FROM ventas WHERE estado='Completada' AND fecha BETWEEN @d1 AND @d2
            GROUP BY substr(fecha,1,10) ORDER BY 1
            """),
        new("Productos más vendidos", """
            SELECT p.codigo AS "Código", p.nombre AS "Producto", SUM(d.cantidad) AS "Unidades",
                   SUM(d.total - d.itbis) AS "Venta neta", SUM(d.total) AS "Total"
            FROM venta_detalle d JOIN ventas v ON v.id=d.venta_id JOIN productos p ON p.id=d.producto_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2
            GROUP BY d.producto_id ORDER BY 3 DESC
            """),
        new("Ganancia por producto", """
            SELECT p.codigo AS "Código", p.nombre AS "Producto", SUM(d.cantidad) AS "Unidades",
                   SUM(d.total - d.itbis) AS "Venta neta", SUM(d.cantidad * d.costo) AS "Costo",
                   SUM(d.total - d.itbis) - SUM(d.cantidad * d.costo) AS "Ganancia"
            FROM venta_detalle d JOIN ventas v ON v.id=d.venta_id JOIN productos p ON p.id=d.producto_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2
            GROUP BY d.producto_id ORDER BY 6 DESC
            """),
        new("Ventas por categoría", """
            SELECT IFNULL(c.nombre,'Sin categoría') AS "Categoría", SUM(d.cantidad) AS "Unidades",
                   SUM(d.itbis) AS "ITBIS", SUM(d.total) AS "Total"
            FROM venta_detalle d JOIN ventas v ON v.id=d.venta_id JOIN productos p ON p.id=d.producto_id
            LEFT JOIN categorias c ON c.id=p.categoria_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2
            GROUP BY c.id ORDER BY 4 DESC
            """),
        new("Ventas por cajero", """
            SELECT u.nombre AS "Usuario", r.nombre AS "Rol", COUNT(*) AS "Facturas", SUM(v.descuento) AS "Descuentos",
                   SUM(v.itbis) AS "ITBIS", SUM(v.total) AS "Total"
            FROM ventas v JOIN usuarios u ON u.id=v.usuario_id JOIN roles r ON r.id=u.rol_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2
            GROUP BY u.id ORDER BY 6 DESC
            """),
        new("Ventas por forma de pago", """
            SELECT metodo_pago AS "Forma de pago", COUNT(*) AS "Facturas", SUM(total) AS "Total"
            FROM ventas WHERE estado='Completada' AND fecha BETWEEN @d1 AND @d2
            GROUP BY metodo_pago ORDER BY 3 DESC
            """),
        new("Ventas por cliente", """
            SELECT c.nombre AS "Cliente", IFNULL(c.documento,'') AS "Cédula / RNC", COUNT(*) AS "Facturas", SUM(v.total) AS "Total"
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2
            GROUP BY c.id ORDER BY 4 DESC
            """),
        new("Compras por proveedor", """
            SELECT p.nombre AS "Proveedor", IFNULL(p.rnc,'') AS "RNC", COUNT(*) AS "Compras", SUM(co.total) AS "Total"
            FROM compras co JOIN proveedores p ON p.id=co.proveedor_id
            WHERE co.fecha BETWEEN @d1 AND @d2
            GROUP BY p.id ORDER BY 4 DESC
            """),
        new("Ventas anuladas", """
            SELECT v.numero AS "Factura", v.fecha AS "Fecha venta", c.nombre AS "Cliente", v.total AS "Total",
                   IFNULL(a.nombre,'') AS "Anulada por", IFNULL(v.fecha_anulacion,'') AS "Fecha anulación",
                   IFNULL(v.motivo_anulacion,'') AS "Motivo"
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id LEFT JOIN usuarios a ON a.id=v.anulada_por
            WHERE v.estado='Anulada' AND v.fecha BETWEEN @d1 AND @d2 ORDER BY v.id DESC
            """),
        new("Ventas con NCF (formato 607 DGII)", """
            SELECT REPLACE(REPLACE(IFNULL(c.documento,''),'-',''),' ','') AS "RNC/Cédula",
                   CASE LENGTH(REPLACE(REPLACE(IFNULL(c.documento,''),'-',''),' ','')) WHEN 9 THEN '1' WHEN 11 THEN '2' ELSE '' END AS "Tipo Id",
                   v.ncf AS "NCF", v.tipo_ncf AS "Tipo", strftime('%Y%m%d', v.fecha) AS "Fecha comprobante",
                   v.total - v.itbis AS "Monto facturado", v.itbis AS "ITBIS facturado",
                   CASE v.metodo_pago WHEN 'Efectivo' THEN v.total ELSE 0 END AS "Efectivo",
                   CASE v.metodo_pago WHEN 'Tarjeta' THEN v.total ELSE 0 END AS "Tarjeta",
                   CASE v.metodo_pago WHEN 'Transferencia' THEN v.total ELSE 0 END AS "Transferencia",
                   v.total AS "Total"
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id
            WHERE v.estado='Completada' AND v.ncf IS NOT NULL AND v.fecha BETWEEN @d1 AND @d2 ORDER BY v.ncf
            """),
        new("Cierres de caja", """
            SELECT cj.id AS "Caja #", u.nombre AS "Cajero", cj.apertura AS "Apertura", IFNULL(cj.cierre,'Abierta') AS "Cierre",
                   cj.fondo AS "Fondo", IFNULL(cj.total_ventas,0) AS "Total", IFNULL(cj.efectivo_esperado,0) AS "Esperado",
                   IFNULL(cj.efectivo_contado,0) AS "Contado", IFNULL(cj.diferencia,0) AS "Diferencia"
            FROM cajas cj JOIN usuarios u ON u.id=cj.usuario_id
            WHERE cj.apertura BETWEEN @d1 AND @d2 ORDER BY cj.id DESC
            """),
        new("Productos con stock bajo", """
            SELECT p.codigo AS "Código", p.nombre AS "Producto", IFNULL(c.nombre,'') AS "Categoría",
                   p.stock AS "Stock", p.stock_minimo AS "Mínimo", MAX(p.stock_minimo*2 - p.stock, 0) AS "Sugerido a comprar"
            FROM productos p LEFT JOIN categorias c ON c.id=p.categoria_id
            WHERE p.activo=1 AND p.stock <= p.stock_minimo ORDER BY p.stock
            """, false),
        new("Valor del inventario por categoría", """
            SELECT IFNULL(c.nombre,'Sin categoría') AS "Categoría", COUNT(*) AS "Productos", SUM(p.stock) AS "Unidades",
                   SUM(p.stock*p.precio_compra) AS "Valor al costo", SUM(p.stock*p.precio_venta) AS "Valor a precio de venta"
            FROM productos p LEFT JOIN categorias c ON c.id=p.categoria_id
            WHERE p.activo=1 GROUP BY c.id ORDER BY 4 DESC
            """, false),
    };

    readonly ComboBox _tipo = Ui.Combo(300);
    readonly DateTimePicker _desde = Ui.Date(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);
    readonly DataGridView _grid = Ui.Grid();
    readonly Label _resumen = Ui.Lbl("", 10, true);
    DataTable _data;

    public ReportsView() : base("Reportes", "Análisis de ventas, ganancias, compras e inventario; exportables a Excel (CSV) y PDF")
    {
        HeaderButton("Exportar PDF", Theme.Danger, ExportPdf, 130);
        HeaderButton("Exportar Excel", Theme.Success, ExportCsv, 140);

        foreach (var r in Reports) _tipo.Items.Add(r.Name);
        _tipo.SelectedIndex = 0;
        var bar = Ui.Toolbar();
        var gen = Ui.Btn("Generar", Theme.Primary, 100);
        gen.Click += (_, _) => Generate();
        bar.Controls.AddRange(new Control[] { Ui.Lbl("Reporte:", 10, true), _tipo, Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, gen });
        _tipo.SelectedIndexChanged += (_, _) =>
        {
            _desde.Enabled = _hasta.Enabled = Current.UsesDates;
            Generate();
        };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 40 };
        _resumen.Location = new Point(0, 6);
        footer.Controls.Add(_resumen);

        var surface = Ui.Surface(_grid, 4);
        Body.Controls.Add(surface);
        Body.Controls.Add(bar);
        Body.Controls.Add(footer);
        surface.BringToFront();
        Load += (_, _) => Generate();
    }

    Report Current => Reports[_tipo.SelectedIndex];

    string Period => Current.UsesDates
        ? $"Del {_desde.Value:dd/MM/yyyy} al {_hasta.Value:dd/MM/yyyy}"
        : $"Al {DateTime.Now:dd/MM/yyyy HH:mm}";

    void Generate()
    {
        if (_desde.Value.Date > _hasta.Value.Date) { Ui.Warn("La fecha inicial no puede ser mayor que la final."); return; }
        _data = Db.Query(Current.Sql, "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value));
        Ui.Bind(_grid, _data);

        var parts = new List<string> { $"{_data.Rows.Count} fila(s)" };
        foreach (var col in new[] { "Facturas", "Unidades", "ITBIS", "Ganancia", "Total", "Valor al costo" })
        {
            if (!_data.Columns.Contains(col) || _data.Rows.Count == 0) continue;
            var sum = _data.Rows.Cast<DataRow>().Sum(r => r[col] is DBNull ? 0m : Convert.ToDecimal(r[col]));
            parts.Add(_data.Columns[col].DataType == typeof(double) ? $"{col}: {Fmt.Money(sum)}" : $"{col}: {sum:N0}");
        }
        _resumen.Text = string.Join("   ·   ", parts);
    }

    string FileName(string ext) =>
        string.Concat(Current.Name.Split(Path.GetInvalidFileNameChars())).Replace(' ', '_') + $"_{DateTime.Now:yyyyMMdd_HHmm}.{ext}";

    void ExportCsv()
    {
        if (_data == null || _data.Rows.Count == 0) { Ui.Warn("No hay datos para exportar."); return; }
        using var dlg = new SaveFileDialog { Filter = "CSV para Excel (*.csv)|*.csv", FileName = FileName("csv"), InitialDirectory = AppPaths.Reportes };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, Ui.Csv(_data), new System.Text.UTF8Encoding(true));
        if (Ui.Confirm("Reporte exportado. ¿Desea abrirlo?")) Ui.OpenFile(dlg.FileName);
    }

    void ExportPdf()
    {
        if (_data == null || _data.Rows.Count == 0) { Ui.Warn("No hay datos para exportar."); return; }
        using var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = FileName("pdf"), InitialDirectory = AppPaths.Reportes };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            ReportPdf.Generate(Current.Name, Period + "   ·   " + _resumen.Text, _data, dlg.FileName);
            if (Ui.Confirm("Reporte exportado. ¿Desea abrirlo?")) Ui.OpenFile(dlg.FileName);
        }
        catch (Exception ex) { Ui.Error("No se pudo generar el PDF:\n" + ex.Message); }
    }
}

