namespace SistemaVentas;

public class DashboardView : ViewBase
{
    readonly Label _ventasHoy = CardValue(), _facturasHoy = CardValue(), _ventasMes = CardValue(), _stockBajo = CardValue();
    readonly Label _hoySub = CardSub(), _facturasSub = CardSub(), _mesSub = CardSub(), _stockSub = CardSub();
    readonly BarChart _chart = new() { Dock = DockStyle.Fill, Title = "Ventas de los últimos 7 días" };
    readonly DataGridView _top = Ui.Grid();
    readonly DataGridView _ultimas = Ui.Grid();
    readonly bool _todas = Session.Can("historial_todas");

    static Label CardValue() => new() { AutoSize = true, Font = Ui.F(17, FontStyle.Bold), ForeColor = Theme.Text, Location = new Point(18, 32) };
    static Label CardSub() => new() { AutoSize = true, Font = Ui.F(9), ForeColor = Theme.Muted, Location = new Point(20, 68) };

    public DashboardView() : base("Dashboard",
        $"{Greeting()}, {Session.Nombre.Split(' ')[0]}. Resumen {(Session.Can("historial_todas") ? "del negocio" : "de sus ventas")} al {DateTime.Now.ToString("dddd d 'de' MMMM", Fmt.Es)}")
    {
        HeaderGhostButton("Actualizar", LoadData, 110);

        var cards = new TableLayoutPanel { Dock = DockStyle.Top, Height = 108, ColumnCount = 4, Padding = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        cards.Controls.Add(Card("VENTAS DE HOY", _ventasHoy, _hoySub, Theme.Primary), 0, 0);
        cards.Controls.Add(Card("FACTURAS DE HOY", _facturasHoy, _facturasSub, Theme.Success), 1, 0);
        cards.Controls.Add(Card("VENTAS DEL MES", _ventasMes, _mesSub, Theme.Purple), 2, 0);
        cards.Controls.Add(Card("PRODUCTOS POR REPONER", _stockBajo, _stockSub, Theme.Warning), 3, 0);

        var middle = new TableLayoutPanel { Dock = DockStyle.Top, Height = 270, ColumnCount = 2, Padding = new Padding(0, 0, 0, 12) };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        var chartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(4) };
        chartPanel.Controls.Add(_chart);
        middle.Controls.Add(chartPanel, 0, 0);
        middle.Controls.Add(Section("Top 5 productos del mes", _top), 1, 0);

        var bottom = Section("Últimas ventas", _ultimas);

        Body.Controls.Add(bottom);
        Body.Controls.Add(middle);
        Body.Controls.Add(cards);
        bottom.BringToFront();

        Load += (_, _) => LoadData();
    }

    static string Greeting() => DateTime.Now.Hour switch { < 12 => "Buenos días", < 19 => "Buenas tardes", _ => "Buenas noches" };

    static Panel Card(string title, Label value, Label sub, Color accent)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 0, 12, 0) };
        var strip = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent };
        var t = new Label { Text = title, AutoSize = true, Font = Ui.F(8.5f, FontStyle.Bold), ForeColor = Theme.Muted, Location = new Point(20, 12) };
        p.Controls.AddRange(new Control[] { strip, t, value, sub });
        return p;
    }

    static Panel Section(string title, DataGridView grid)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(14, 10, 14, 10) };
        var t = new Label { Text = title, Dock = DockStyle.Top, Height = 30, Font = Ui.F(11, FontStyle.Bold), ForeColor = Theme.Text };
        p.Controls.Add(grid);
        p.Controls.Add(t);
        grid.BringToFront();
        return p;
    }

    void LoadData()
    {
        var hoy = DateTime.Today;
        var inicioMes = new DateTime(hoy.Year, hoy.Month, 1);
        string filtro = _todas ? "" : " AND usuario_id=@u";
        object[] P(DateTime d1, DateTime d2) => new object[] { "@d1", Fmt.DayStart(d1), "@d2", Fmt.DayEnd(d2), "@u", Session.UserId };
        DataRow Totals(DateTime d1, DateTime d2) =>
            Db.Query($"SELECT COUNT(*) AS n, IFNULL(SUM(total),0) AS t FROM ventas WHERE estado='Completada' AND fecha BETWEEN @d1 AND @d2{filtro}", P(d1, d2)).Rows[0];

        var hoyRow = Totals(hoy, hoy);
        var ayerRow = Totals(hoy.AddDays(-1), hoy.AddDays(-1));
        var mesRow = Totals(inicioMes, hoy);
        long nHoy = Convert.ToInt64(hoyRow["n"]);
        decimal tHoy = Convert.ToDecimal(hoyRow["t"]), tAyer = Convert.ToDecimal(ayerRow["t"]);

        _ventasHoy.Text = Fmt.Money(tHoy);
        if (tAyer > 0)
        {
            var pct = (tHoy - tAyer) / tAyer * 100;
            _hoySub.Text = $"{(pct >= 0 ? "▲" : "▼")} {Math.Abs(pct):0.#}% vs. ayer ({Fmt.Money(tAyer)})";
            _hoySub.ForeColor = pct >= 0 ? Theme.SuccessText : Theme.DangerText;
        }
        else _hoySub.Text = nHoy > 0 ? $"Ticket promedio: {Fmt.Money(tHoy / nHoy)}" : "Sin ventas registradas hoy";

        _facturasHoy.Text = nHoy.ToString("N0");
        var anuladas = Convert.ToInt64(Db.Scalar($"SELECT COUNT(*) FROM ventas WHERE estado='Anulada' AND fecha BETWEEN @d1 AND @d2{filtro}", P(hoy, hoy)));
        _facturasSub.Text = anuladas > 0 ? $"{anuladas} anulada(s) hoy" : nHoy > 0 ? $"Ticket prom. {Fmt.Money(tHoy / nHoy)}" : "Ninguna aún";
        _ventasMes.Text = Fmt.Money(Convert.ToDecimal(mesRow["t"]));
        _mesSub.Text = $"{Convert.ToInt64(mesRow["n"]):N0} factura(s) en {hoy.ToString("MMMM", Fmt.Es)}";

        var bajos = Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM productos WHERE activo=1 AND stock<=stock_minimo"));
        var agotados = Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM productos WHERE activo=1 AND stock<=0"));
        _stockBajo.Text = bajos.ToString("N0");
        _stockBajo.ForeColor = bajos > 0 ? Theme.WarningText : Theme.Text;
        _stockSub.Text = agotados > 0 ? $"{agotados} agotado(s)" : "Ningún producto agotado";

        var desde = hoy.AddDays(-6);
        var porDia = Db.Query($"""
            SELECT substr(fecha,1,10) AS dia, SUM(total) AS t FROM ventas
            WHERE estado='Completada' AND fecha BETWEEN @d1 AND @d2{filtro} GROUP BY dia
            """, P(desde, hoy)).Rows.Cast<DataRow>().ToDictionary(r => (string)r["dia"], r => Convert.ToDecimal(r["t"]));
        _chart.Data = Enumerable.Range(0, 7).Select(i => desde.AddDays(i))
            .Select(d => (d.ToString("ddd dd", Fmt.Es), porDia.TryGetValue(d.ToString("yyyy-MM-dd"), out var v) ? v : 0m)).ToList();
        _chart.Invalidate();

        string vf = filtro.Replace("usuario_id", "v.usuario_id");
        Ui.Bind(_top, Db.Query($"""
            SELECT d.descripcion AS "Producto", SUM(d.cantidad) AS "Unidades", SUM(d.total) AS "Total"
            FROM venta_detalle d JOIN ventas v ON v.id=d.venta_id
            WHERE v.estado='Completada' AND v.fecha BETWEEN @d1 AND @d2{vf}
            GROUP BY d.producto_id ORDER BY 2 DESC LIMIT 5
            """, P(inicioMes, hoy)));

        Ui.Bind(_ultimas, Db.Query($"""
            SELECT v.numero AS "Factura", IFNULL(v.ncf,'') AS "NCF", v.fecha AS "Fecha", c.nombre AS "Cliente", u.nombre AS "Cajero",
                   v.metodo_pago AS "Pago", v.total AS "Total", v.estado AS "Estado"
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id JOIN usuarios u ON u.id=v.usuario_id
            WHERE 1=1{vf}
            ORDER BY v.id DESC LIMIT 15
            """, "@u", Session.UserId));
    }
}
