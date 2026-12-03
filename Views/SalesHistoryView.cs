namespace SistemaVentas;

public class SalesHistoryView : ViewBase
{
    readonly DataGridView _grid = Ui.Grid();
    readonly DateTimePicker _desde = Ui.Date(DateTime.Today.AddDays(-30));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);
    readonly TextBox _buscar = Ui.Txt(220);
    readonly Label _resumen = Ui.Lbl("", 10, true);
    readonly bool _todas = Session.Can("historial_todas");

    public SalesHistoryView() : base("Historial de ventas",
        Session.Can("historial_todas") ? "Todas las ventas registradas" : "Sus ventas registradas")
    {
        var bar = Ui.Toolbar();
        var buscar = Ui.Btn("Buscar", Theme.Primary, 90);
        buscar.Click += (_, _) => LoadData();
        var detalle = Ui.GhostBtn("Ver detalle", 110);
        detalle.Click += (_, _) => ShowDetail();
        var pdf = Ui.GhostBtn("Factura PDF", 115);
        pdf.Click += (_, _) => Reprint();
        var ticket = Ui.GhostBtn("Ticket 80 mm", 120);
        ticket.Click += (_, _) => Reprint("Ticket 80 mm");
        HeaderGhostButton("Exportar Excel", () => Ui.ExportCsv(_grid.DataSource as DataTable, "Historial_ventas"), 140);
        _buscar.PlaceholderText = "Factura, NCF, cliente o RNC";
        bar.Controls.AddRange(new Control[] { Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, _buscar, buscar, detalle, pdf, ticket });
        if (Session.Can("anular_ventas"))
        {
            var anular = Ui.Btn("Anular venta", Theme.Danger, 120);
            anular.Click += (_, _) => Anular();
            bar.Controls.Add(anular);
        }

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 40 };
        _resumen.Location = new Point(0, 4);
        footer.Controls.Add(_resumen);

        var surface = Ui.Surface(_grid, 4);
        Body.Controls.Add(surface);
        Body.Controls.Add(bar);
        Body.Controls.Add(footer);
        surface.BringToFront();

        _buscar.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; LoadData(); } };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowDetail(); };
        _grid.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewRow r in _grid.Rows)
                if (Convert.ToString(r.Cells["Estado"].Value) == "Anulada")
                    r.DefaultCellStyle.ForeColor = Theme.DangerText;
        };
        Load += (_, _) => LoadData();
    }

    void LoadData()
    {
        var dt = Db.Query($"""
            SELECT v.id, v.numero AS "Factura", IFNULL(v.ncf,'') AS "NCF", v.fecha AS "Fecha", c.nombre AS "Cliente", u.nombre AS "Cajero",
                   v.metodo_pago AS "Pago", v.subtotal AS "Subtotal", v.descuento AS "Descuento", v.itbis AS "ITBIS",
                   v.total AS "Total", v.estado AS "Estado"
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id JOIN usuarios u ON u.id=v.usuario_id
            WHERE v.fecha BETWEEN @d1 AND @d2 AND (v.numero LIKE @q OR IFNULL(v.ncf,'') LIKE @q OR c.nombre LIKE @q OR c.documento LIKE @q)
            {(_todas ? "" : "AND v.usuario_id=@u")}
            ORDER BY v.id DESC
            """,
            "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value), "@q", "%" + _buscar.Text.Trim() + "%", "@u", Session.UserId);
        Ui.Bind(_grid, dt);

        var ok = dt.Rows.Cast<DataRow>().Where(r => (string)r["Estado"] == "Completada").ToList();
        decimal total = ok.Sum(r => Convert.ToDecimal(r["Total"]));
        decimal itbis = ok.Sum(r => Convert.ToDecimal(r["ITBIS"]));
        int anuladas = dt.Rows.Count - ok.Count;
        _resumen.Text = $"{ok.Count} venta(s) completada(s)   ·   ITBIS: {Fmt.Money(itbis)}   ·   Total vendido: {Fmt.Money(total)}" +
                        (anuladas > 0 ? $"   ·   {anuladas} anulada(s)" : "");
    }

    void ShowDetail()
    {
        var r = Ui.SelectedRow(_grid);
        if (r == null) { Ui.Warn("Seleccione una venta."); return; }
        var dt = Db.Query("""
            SELECT p.codigo AS "Código", d.descripcion AS "Producto", d.cantidad AS "Cantidad", d.precio AS "Precio",
                   d.descuento_pct AS "Desc. %", d.descuento AS "Descuento", d.itbis AS "ITBIS", d.total AS "Total"
            FROM venta_detalle d JOIN productos p ON p.id=d.producto_id WHERE d.venta_id=@id ORDER BY d.id
            """, "@id", r["id"]);
        Ui.ShowTable("Detalle de venta", $"Factura {r["Factura"]} · {r["Cliente"]} · {r["Fecha"]} · Total {Fmt.Money(Convert.ToDecimal(r["Total"]))} · {r["Estado"]}", dt);
    }

    void Reprint(string formato = null)
    {
        var id = Ui.SelectedId(_grid);
        if (id == null) { Ui.Warn("Seleccione una venta."); return; }
        try { Ui.OpenFile(InvoicePdf.Generate(id.Value, formato: formato)); }
        catch (Exception ex) { Ui.Error("No se pudo generar la factura:\n" + ex.Message); }
    }

    void Anular()
    {
        var r = Ui.SelectedRow(_grid);
        if (r == null) { Ui.Warn("Seleccione una venta."); return; }
        if ((string)r["Estado"] == "Anulada") { Ui.Warn("Esta venta ya está anulada."); return; }
        var numero = (string)r["Factura"];
        var motivo = Ui.Prompt("Anular venta " + numero, "Motivo de la anulación (obligatorio):");
        if (motivo == null) return;
        if (motivo.Length < 3) { Ui.Warn("Debe indicar el motivo de la anulación."); return; }
        if (!Ui.Confirm($"¿Anular la venta {numero}?\nLos productos regresarán al inventario. Esta acción no se puede deshacer.")) return;

        long id = Convert.ToInt64(r["id"]);
        try
        {
            SalesService.Cancel(id, motivo);
            Ui.Toast($"Venta {numero} anulada. Inventario restablecido.");
            LoadData();
        }
        catch (Exception ex) { Ui.Error("No se pudo anular la venta:\n" + ex.Message); }
    }
}
