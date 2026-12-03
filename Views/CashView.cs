namespace SistemaVentas;

/// <summary>Apertura, movimientos de efectivo, corte y cierre (cuadre) de caja.</summary>
public class CashView : ViewBase
{
    readonly Panel _current = new() { Dock = DockStyle.Top, Height = 250 };
    readonly DataGridView _hist = Ui.Grid();
    readonly DateTimePicker _desde = Ui.Date(DateTime.Today.AddDays(-30));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);
    readonly bool _todas = Session.Can("historial_todas");

    public CashView() : base("Caja", "Apertura con fondo, entradas y salidas de efectivo, y cierre con cuadre")
    {
        var histBar = Ui.Toolbar();
        var buscar = Ui.Btn("Buscar", Theme.Primary, 90);
        buscar.Click += (_, _) => LoadHistory();
        var pdf = Ui.GhostBtn("Ver reporte PDF", 140);
        pdf.Click += (_, _) => { var id = Ui.SelectedId(_hist); if (id == null) Ui.Warn("Seleccione una caja."); else OpenReport(id.Value); };
        var title = Ui.Lbl("Historial de cajas", 12, true);
        title.Margin = new Padding(0, 12, 20, 0);
        histBar.Controls.AddRange(new Control[] { title, Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, buscar, pdf });

        var surface = Ui.Surface(_hist, 4);
        Body.Controls.Add(surface);
        Body.Controls.Add(histBar);
        Body.Controls.Add(_current);
        surface.BringToFront();
        _hist.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenReport(Ui.SelectedId(_hist).Value); };
        _hist.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewRow r in _hist.Rows)
            {
                if (Convert.ToString(r.Cells["Estado"].Value) == "Abierta") r.DefaultCellStyle.ForeColor = Theme.SuccessText;
                else if (r.Cells["Diferencia"].Value is double d && Math.Abs(d) >= 0.01)
                    r.Cells["Diferencia"].Style.ForeColor = Theme.DangerText;
            }
        };

        Load += (_, _) => { BuildCurrent(); LoadHistory(); };
    }

    static Panel Card(string title, string value, Color accent, string sub = null)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 0, 10, 10) };
        p.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent });
        p.Controls.Add(new Label { Text = title, AutoSize = true, Location = new Point(16, 10), Font = Ui.F(8.5f, FontStyle.Bold), ForeColor = Theme.Muted });
        p.Controls.Add(new Label { Text = value, AutoSize = true, Location = new Point(15, 30), Font = Ui.F(15, FontStyle.Bold), ForeColor = Theme.Text });
        if (sub != null) p.Controls.Add(new Label { Text = sub, AutoSize = true, Location = new Point(17, 60), Font = Ui.F(8.5f), ForeColor = Theme.Muted });
        return p;
    }

    void BuildCurrent()
    {
        foreach (Control c in _current.Controls.Cast<Control>().ToList()) { _current.Controls.Remove(c); c.Dispose(); }
        var id = CashService.CurrentId(Session.UserId);

        if (id == null)
        {
            _current.Height = 120;
            var box = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(20), Margin = new Padding(0, 0, 0, 12) };
            var icon = new CircleIcon("$", Theme.Warning) { Location = new Point(22, 26), Size = new Size(48, 48) };
            var t = Ui.Lbl("No tiene una caja abierta", 13, true); t.Location = new Point(86, 24);
            var s = Ui.Lbl("Abra la caja indicando el efectivo inicial (fondo) para comenzar a vender.", 10, false, Theme.Muted); s.Location = new Point(88, 54);
            var open = Ui.Btn("Abrir caja", Theme.Success, 150, 40);
            open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            open.Location = new Point(box.Width - 180, 36);
            open.Click += (_, _) => Open();
            box.Controls.AddRange(new Control[] { icon, t, s, open });
            box.Resize += (_, _) => open.Left = box.ClientSize.Width - 180;
            var wrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 0, 12) };
            wrap.Controls.Add(box);
            _current.Controls.Add(wrap);
            return;
        }

        var sm = CashService.Summary(id.Value);
        _current.Height = 268;
        var actions = Ui.Toolbar();
        var lbl = Ui.Lbl($"● Caja #{sm.CajaId} abierta desde {sm.Apertura:hh:mm tt}", 11, true, Theme.SuccessText);
        lbl.Margin = new Padding(0, 12, 20, 0);
        var ingreso = Ui.GhostBtn("+ Ingreso", 100);
        ingreso.Click += (_, _) => Movement(id.Value, "Ingreso");
        var retiro = Ui.GhostBtn("− Retiro", 100);
        retiro.Click += (_, _) => Movement(id.Value, "Retiro");
        var corte = Ui.GhostBtn("Corte parcial (PDF)", 160);
        corte.Click += (_, _) => OpenReport(id.Value);
        var cerrar = Ui.Btn("Cerrar caja", Theme.Danger, 130);
        cerrar.Click += (_, _) => Close(id.Value);
        actions.Controls.AddRange(new Control[] { lbl, ingreso, retiro, corte, cerrar });

        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
        for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        cards.Controls.Add(Card("FONDO INICIAL", Fmt.Money(sm.Fondo), Theme.Neutral), 0, 0);
        cards.Controls.Add(Card("VENTAS EN EFECTIVO", Fmt.Money(sm.VentasEfectivo), Theme.Success), 1, 0);
        cards.Controls.Add(Card("TARJETA + TRANSFERENCIA", Fmt.Money(sm.VentasTarjeta + sm.VentasTransferencia), Theme.Primary,
            $"Tarjeta {Fmt.Money(sm.VentasTarjeta)} · Transf. {Fmt.Money(sm.VentasTransferencia)}"), 2, 0);
        cards.Controls.Add(Card("TOTAL VENDIDO", Fmt.Money(sm.TotalVentas), Theme.Purple, $"{sm.Facturas} factura(s)" + (sm.Anuladas > 0 ? $" · {sm.Anuladas} anulada(s)" : "")), 3, 0);
        cards.Controls.Add(Card("INGRESOS DE EFECTIVO", Fmt.Money(sm.Ingresos), Theme.Success), 0, 1);
        cards.Controls.Add(Card("RETIROS DE EFECTIVO", Fmt.Money(sm.Retiros), Theme.Danger), 1, 1);
        var esperado = Card("EFECTIVO ESPERADO EN CAJA", Fmt.Money(sm.EfectivoEsperado), Theme.Warning, "Fondo + efectivo + ingresos − retiros");
        cards.Controls.Add(esperado, 2, 1);
        cards.SetColumnSpan(esperado, 2);

        _current.Controls.Add(cards);
        _current.Controls.Add(actions);
        cards.BringToFront();
    }

    void Open()
    {
        var fondo = Ui.PromptAmount("Abrir caja", "Fondo inicial (efectivo en la gaveta):");
        if (fondo == null) return;
        try
        {
            var id = CashService.Open(fondo.Value);
            Ui.Toast($"Caja #{id} abierta con {Fmt.Money(fondo.Value)}.");
            BuildCurrent();
            LoadHistory();
        }
        catch (Exception ex) { Ui.Warn(ex.Message); }
    }

    void Movement(long cajaId, string tipo)
    {
        var monto = Ui.PromptAmount(tipo == "Retiro" ? "Retiro de efectivo" : "Ingreso de efectivo", "Monto:");
        if (monto == null) return;
        var motivo = Ui.Prompt("Motivo", "Indique el motivo (ej. pago a suplidor, cambio, depósito):");
        if (string.IsNullOrWhiteSpace(motivo)) { Ui.Warn("Debe indicar el motivo."); return; }
        try
        {
            CashService.Movement(cajaId, tipo, monto.Value, motivo);
            Ui.Toast($"{tipo} de {Fmt.Money(monto.Value)} registrado.");
            BuildCurrent();
        }
        catch (Exception ex) { Ui.Warn(ex.Message); }
    }

    void Close(long cajaId)
    {
        using var dlg = new CloseCashDialog(CashService.Summary(cajaId));
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            var dif = CashService.Close(cajaId, dlg.Contado, dlg.Notas);
            var msg = dif == 0 ? "La caja cuadró exactamente." : dif > 0 ? $"Sobrante: {Fmt.Money(dif)}" : $"Faltante: {Fmt.Money(-dif)}";
            BuildCurrent();
            LoadHistory();
            if (Ui.Confirm($"Caja #{cajaId} cerrada.\n{msg}\n\n¿Desea abrir el reporte de cierre para imprimirlo?"))
                OpenReport(cajaId);
        }
        catch (Exception ex) { Ui.Error(ex.Message); }
    }

    void OpenReport(long cajaId)
    {
        try { Ui.OpenFile(CashPdf.Generate(cajaId)); }
        catch (Exception ex) { Ui.Error("No se pudo generar el reporte:\n" + ex.Message); }
    }

    void LoadHistory()
    {
        Ui.Bind(_hist, Db.Query($"""
            SELECT c.id, c.id AS "Caja #", u.nombre AS "Cajero", c.apertura AS "Apertura", IFNULL(c.cierre,'') AS "Cierre",
                   c.fondo AS "Fondo", IFNULL(c.total_ventas, (SELECT IFNULL(SUM(total),0) FROM ventas v WHERE v.caja_id=c.id AND v.estado='Completada')) AS "Ventas",
                   c.efectivo_esperado AS "Esperado", c.efectivo_contado AS "Contado", c.diferencia AS "Diferencia", c.estado AS "Estado"
            FROM cajas c JOIN usuarios u ON u.id=c.usuario_id
            WHERE c.apertura BETWEEN @d1 AND @d2 {(_todas ? "" : "AND c.usuario_id=@u")}
            ORDER BY c.id DESC
            """, "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value), "@u", Session.UserId));
    }
}

/// <summary>Cuadre: el cajero cuenta el efectivo y el sistema calcula la diferencia.</summary>
public class CloseCashDialog : DialogForm
{
    readonly NumericUpDown _contado = Ui.Num(2, width: 220);
    readonly TextBox _notas = Ui.Txt(400);
    readonly Label _dif = Ui.Lbl("", 12, true);
    readonly decimal _esperado;

    public decimal Contado => _contado.Value;
    public string Notas => _notas.Text.Trim();

    public CloseCashDialog(CashSummary s) : base($"Cerrar caja #{s.CajaId}", 460)
    {
        _esperado = s.EfectivoEsperado;
        BtnOk.Text = "Cerrar caja";
        BtnOk.BackColor = Theme.Danger;
        void Add(Control c) { Body.Controls.Add(c); Body.SetFlowBreak(c, true); }
        Add(Ui.Lbl($"Ventas totales: {Fmt.Money(s.TotalVentas)}  ({s.Facturas} facturas)", 10, false, Theme.Muted));
        Add(Ui.Lbl($"Fondo {Fmt.Money(s.Fondo)} + efectivo {Fmt.Money(s.VentasEfectivo)} + ingresos {Fmt.Money(s.Ingresos)} − retiros {Fmt.Money(s.Retiros)}", 9, false, Theme.Muted));
        Add(Ui.Lbl($"Efectivo esperado: {Fmt.Money(_esperado)}", 12, true));
        Add(Ui.Lbl("Efectivo contado en la gaveta:", 10, true));
        _contado.Font = Ui.F(14, FontStyle.Bold);
        Add(_contado);
        Add(_dif);
        Add(Ui.Lbl("Notas (opcional):", 10, true));
        Add(_notas);
        _contado.ValueChanged += (_, _) => UpdateDiff();
        UpdateDiff();
        FinishLayout(330);
        Shown += (_, _) => { _contado.Select(0, _contado.Text.Length); _contado.Focus(); };
    }

    void UpdateDiff()
    {
        var d = _contado.Value - _esperado;
        _dif.Text = d == 0 ? "✓ Caja cuadrada" : d > 0 ? $"Sobrante: {Fmt.Money(d)}" : $"Faltante: {Fmt.Money(-d)}";
        _dif.ForeColor = d == 0 ? Theme.SuccessText : Theme.DangerText;
    }

    protected override bool OnAccept()
    {
        var d = _contado.Value - _esperado;
        if (d != 0 && Notas == "" && !Ui.Confirm($"Hay una diferencia de {Fmt.Money(d)} y no escribió ninguna nota.\n¿Cerrar la caja de todos modos?"))
            return false;
        return true;
    }
}

/// <summary>Bitácora de auditoría.</summary>
public class AuditView : ViewBase
{
    readonly DataGridView _grid = Ui.Grid();
    readonly DateTimePicker _desde = Ui.Date(DateTime.Today.AddDays(-7));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);
    readonly ComboBox _usuario = Ui.Combo(200);
    readonly TextBox _buscar = Ui.Txt(200);
    readonly Label _count = Ui.Lbl("", 9.5f, false, Theme.Muted);
    DataTable _data;

    public AuditView() : base("Bitácora de auditoría", "Registro de accesos y operaciones importantes: quién, qué y cuándo")
    {
        HeaderGhostButton("Exportar Excel", () => Ui.ExportCsv(_data, "Bitacora"), 140);
        var bar = Ui.Toolbar();
        var buscar = Ui.Btn("Buscar", Theme.Primary, 90);
        buscar.Click += (_, _) => LoadData();
        bar.Controls.AddRange(new Control[] { Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, Ui.Lbl("Usuario:"), _usuario, Ui.Lbl("Texto:"), _buscar, buscar, _count });
        var surface = Ui.Surface(_grid, 4);
        Body.Controls.Add(surface);
        Body.Controls.Add(bar);
        surface.BringToFront();
        _buscar.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; LoadData(); } };
        _grid.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var a = Convert.ToString(r.Cells["Acción"].Value);
                if (a.Contains("fallido") || a.Contains("anulada") || a.Contains("Bloqueo") || a.Contains("Error"))
                    r.Cells["Acción"].Style.ForeColor = Theme.DangerText;
            }
        };
        Load += (_, _) =>
        {
            var users = Db.Query("SELECT DISTINCT usuario AS nombre FROM auditoria WHERE IFNULL(usuario,'')<>'' ORDER BY 1");
            var all = users.NewRow(); all["nombre"] = "(Todos)";
            users.Rows.InsertAt(all, 0);
            Ui.BindCombo(_usuario, users, "nombre", "nombre");
            LoadData();
        };
    }

    void LoadData()
    {
        var u = _usuario.SelectedValue as string;
        _data = Db.Query("""
            SELECT id, fecha AS "Fecha", IFNULL(usuario,'') AS "Usuario", accion AS "Acción", IFNULL(detalle,'') AS "Detalle"
            FROM auditoria
            WHERE fecha BETWEEN @d1 AND @d2 AND (@u='(Todos)' OR usuario=@u) AND (accion LIKE @q OR detalle LIKE @q)
            ORDER BY id DESC LIMIT 5000
            """, "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value), "@u", u ?? "(Todos)", "@q", "%" + _buscar.Text.Trim() + "%");
        Ui.Bind(_grid, _data);
        if (_grid.Columns.Contains("Detalle")) _grid.Columns["Detalle"].FillWeight = 250;
        _count.Text = $"{_data.Rows.Count} evento(s)";
    }
}
