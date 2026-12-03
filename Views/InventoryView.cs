namespace SistemaVentas;

/// <summary>Existencias, alertas de stock bajo, ajustes y kardex de movimientos.</summary>
public class InventoryView : ViewBase
{
    readonly DataGridView _stock = Ui.Grid();
    readonly TextBox _buscar = Ui.Txt(240);
    readonly CheckBox _soloBajo = Ui.Check("Solo stock bajo / agotado");
    readonly Label _valor = Ui.Lbl("", 10, true);

    readonly DataGridView _kardex = Ui.Grid();
    readonly DateTimePicker _desde = Ui.Date(DateTime.Today.AddDays(-30));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);
    readonly ComboBox _prodFiltro = Ui.Combo(320);

    public InventoryView() : base("Inventario", "Existencias actuales, alertas de reposición y movimientos (kardex)")
    {
        var tabs = new TabStrip();
        HeaderGhostButton("Exportar Excel", () => Ui.ExportCsv((tabs.SelectedIndex == 0 ? _stock : _kardex).DataSource as DataTable,
            tabs.SelectedIndex == 0 ? "Existencias" : "Kardex"), 140);

        // ----- Existencias -----
        var p1 = new Panel { BackColor = Theme.Background };
        var bar = Ui.Toolbar();
        bar.Controls.AddRange(new Control[] { Ui.Lbl("Buscar:"), _buscar, _soloBajo });
        if (Session.Can("ajuste_inventario"))
        {
            var ajustar = Ui.Btn("Ajustar stock", Theme.Warning, 130);
            ajustar.Click += (_, _) => Adjust();
            bar.Controls.Add(ajustar);
        }
        _valor.Margin = new Padding(16, 11, 0, 0);
        bar.Controls.Add(_valor);
        var s1 = Ui.Surface(_stock, 4);
        p1.Controls.Add(s1);
        p1.Controls.Add(bar);
        s1.BringToFront();
        _buscar.TextChanged += (_, _) => LoadStock();
        _soloBajo.CheckedChanged += (_, _) => LoadStock();
        _stock.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewRow r in _stock.Rows)
            {
                var estado = Convert.ToString(r.Cells["Estado"].Value);
                if (estado == "Agotado") r.DefaultCellStyle.BackColor = Theme.RowDanger;
                else if (estado == "Stock bajo") r.DefaultCellStyle.BackColor = Theme.RowWarning;
            }
        };

        // ----- Kardex -----
        var p2 = new Panel { BackColor = Theme.Background };
        var bar2 = Ui.Toolbar();
        var buscar = Ui.Btn("Buscar", Theme.Primary, 90);
        buscar.Click += (_, _) => LoadKardex();
        bar2.Controls.AddRange(new Control[] { Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, Ui.Lbl("Producto:"), _prodFiltro, buscar });
        var s2 = Ui.Surface(_kardex, 4);
        p2.Controls.Add(s2);
        p2.Controls.Add(bar2);
        s2.BringToFront();
        _kardex.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewRow r in _kardex.Rows)
                r.Cells["Cantidad"].Style.ForeColor = Convert.ToInt64(r.Cells["Cantidad"].Value) < 0 ? Theme.DangerText : Theme.SuccessText;
        };

        tabs.Add("Existencias", p1);
        tabs.Add("Movimientos (kardex)", p2);
        tabs.SelectedChanged += i => { if (i == 1) LoadKardex(); };
        Body.Controls.Add(tabs);

        Load += (_, _) =>
        {
            var prods = Db.Query("SELECT id, codigo || '  ·  ' || nombre AS nombre FROM productos WHERE activo=1 ORDER BY nombre");
            var all = prods.NewRow(); all["id"] = 0L; all["nombre"] = "(Todos los productos)";
            prods.Rows.InsertAt(all, 0);
            Ui.BindCombo(_prodFiltro, prods);
            LoadStock();
        };
    }

    void LoadStock()
    {
        var dt = Db.Query($"""
            SELECT p.id, p.codigo AS "Código", p.nombre AS "Producto", IFNULL(c.nombre,'—') AS "Categoría",
                   p.stock AS "Stock", p.stock_minimo AS "Mínimo", p.precio_compra AS "Costo",
                   p.stock * p.precio_compra AS "Valor inventario",
                   CASE WHEN p.stock <= 0 THEN 'Agotado' WHEN p.stock <= p.stock_minimo THEN 'Stock bajo' ELSE 'Normal' END AS "Estado"
            FROM productos p LEFT JOIN categorias c ON c.id=p.categoria_id
            WHERE p.activo=1 AND (p.nombre LIKE @q OR p.codigo LIKE @q)
            {(_soloBajo.Checked ? "AND p.stock <= p.stock_minimo" : "")}
            ORDER BY (p.stock <= p.stock_minimo) DESC, p.nombre
            """, "@q", "%" + _buscar.Text.Trim() + "%");
        Ui.Bind(_stock, dt);

        var valor = Db.Dec("SELECT IFNULL(SUM(stock*precio_compra),0) FROM productos WHERE activo=1");
        var bajos = Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM productos WHERE activo=1 AND stock<=stock_minimo"));
        _valor.Text = $"Valor del inventario: {Fmt.Money(valor)}   ·   {bajos} producto(s) para reponer";
    }

    void LoadKardex()
    {
        long prod = _prodFiltro.SelectedValue == null ? 0 : Convert.ToInt64(_prodFiltro.SelectedValue);
        Ui.Bind(_kardex, Db.Query("""
            SELECT m.id, m.fecha AS "Fecha", p.codigo AS "Código", p.nombre AS "Producto", m.tipo AS "Tipo",
                   m.cantidad AS "Cantidad", m.stock_resultante AS "Stock resultante", IFNULL(m.referencia,'') AS "Referencia",
                   IFNULL(u.nombre,'Sistema') AS "Usuario"
            FROM movimientos m JOIN productos p ON p.id=m.producto_id LEFT JOIN usuarios u ON u.id=m.usuario_id
            WHERE m.fecha BETWEEN @d1 AND @d2 AND (@p=0 OR m.producto_id=@p)
            ORDER BY m.id DESC
            """, "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value), "@p", prod));
    }

    void Adjust()
    {
        var r = Ui.SelectedRow(_stock);
        if (r == null) { Ui.Warn("Seleccione un producto."); return; }
        using var dlg = new AdjustDialog((long)r["id"], (string)r["Producto"], Convert.ToInt32(r["Stock"]));
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) LoadStock();
    }
}

public class AdjustDialog : DialogForm
{
    readonly long _id;
    readonly int _actual;
    readonly ComboBox _tipo = Ui.Combo(360);
    readonly NumericUpDown _cant = Ui.Num(0, 1_000_000, 160);
    readonly TextBox _motivo = Ui.Txt(360);

    public AdjustDialog(long id, string producto, int actual) : base("Ajustar existencias", 420)
    {
        _id = id;
        _actual = actual;
        var info = Ui.Lbl($"{producto}\nExistencia actual: {actual}", 10, true);
        Body.Controls.Add(info); Body.SetFlowBreak(info, true);
        _tipo.Items.AddRange(new object[] { "Entrada (sumar)", "Salida (restar)", "Fijar existencia (conteo físico)" });
        _tipo.SelectedIndex = 0;
        foreach (var (label, c) in new (string, Control)[] { ("Tipo de ajuste", _tipo), ("Cantidad", _cant), ("Motivo (obligatorio)", _motivo) })
        {
            var l = Ui.Lbl(label, 9.5f, true);
            Body.Controls.Add(l); Body.SetFlowBreak(l, true);
            Body.Controls.Add(c); Body.SetFlowBreak(c, true);
        }
        FinishLayout(270);
    }

    protected override bool OnAccept()
    {
        if (_motivo.Text.Trim().Length < 3) { Ui.Warn("Indique el motivo del ajuste."); return false; }
        int cant = (int)_cant.Value;
        int delta = _tipo.SelectedIndex switch { 0 => cant, 1 => -cant, _ => cant - _actual };
        if (delta == 0) { Ui.Warn("El ajuste no cambia la existencia."); return false; }
        string tipo = _tipo.SelectedIndex == 2 ? "Ajuste" : delta > 0 ? "Entrada" : "Salida";
        try
        {
            Db.Tx((c, tx) =>
            {
                var nuevo = Inventory.Move(c, tx, _id, delta, tipo, "Ajuste: " + _motivo.Text.Trim());
                Audit.Log(c, tx, "Ajuste de inventario", $"Producto #{_id} · {(delta > 0 ? "+" : "")}{delta} → {nuevo} · {_motivo.Text.Trim()}");
            });
            Ui.Toast("Existencia ajustada.");
            return true;
        }
        catch (Exception ex) { Ui.Warn(ex.Message); return false; }
    }
}
