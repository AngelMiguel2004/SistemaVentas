namespace SistemaVentas;

/// <summary>Registro de compras a proveedores (entrada de inventario) e historial.</summary>
public class PurchasesView : ViewBase, IPendingWork
{
    public bool HasPendingWork => _lines.Count > 0;

    class Line
    {
        public long ProductoId;
        public string Codigo = "", Nombre = "";
        public int Cantidad;
        public decimal Costo;
        public decimal Subtotal => Cantidad * Costo;
    }

    readonly List<Line> _lines = new();
    readonly ComboBox _proveedor = Ui.Combo(320);
    readonly TextBox _documento = Ui.Txt(180);
    readonly ComboBox _producto = Ui.Combo(380, editable: true);
    readonly NumericUpDown _cant = Ui.Num(0, 1_000_000, 90, 1);
    readonly NumericUpDown _costo = Ui.Num(2, width: 130);
    readonly DataGridView _grid = Ui.Grid();
    readonly Label _total = Ui.Lbl("Total: RD$ 0.00", 14, true, Theme.PrimaryText);

    readonly DataGridView _hist = Ui.Grid();
    readonly DateTimePicker _desde = Ui.Date(DateTime.Today.AddDays(-30));
    readonly DateTimePicker _hasta = Ui.Date(DateTime.Today);

    public PurchasesView() : base("Compras", "Registre las compras a proveedores; el inventario y el costo se actualizan automáticamente")
    {
        var tabs = new TabStrip();
        tabs.Add("Nueva compra", BuildNewTab());
        tabs.Add("Historial de compras", BuildHistoryTab());
        tabs.SelectedChanged += i => { if (i == 1) LoadHistory(); };
        Body.Controls.Add(tabs);
        Load += (_, _) => { LoadCombos(); RefreshLines(); };
    }

    Panel BuildNewTab()
    {
        var page = new Panel { BackColor = Theme.Background };

        var bar1 = Ui.Toolbar();
        bar1.Controls.AddRange(new Control[] { Ui.Lbl("Proveedor:", 10, true), _proveedor, Ui.Lbl("No. factura del proveedor:"), _documento });

        var bar2 = Ui.Toolbar();
        var add = Ui.Btn("Agregar", Theme.Primary, 100);
        add.Click += (_, _) => AddLine();
        bar2.Controls.AddRange(new Control[] { Ui.Lbl("Producto:", 10, true), _producto, Ui.Lbl("Cant."), _cant, Ui.Lbl("Costo unit."), _costo, add });
        _producto.SelectedIndexChanged += (_, _) =>
        {
            if (_producto.SelectedItem is DataRowView r) _costo.Value = Math.Min(Convert.ToDecimal(r["precio_compra"]), _costo.Maximum);
        };
        _producto.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _cant.Focus(); } };

        _grid.AutoGenerateColumns = false;
        foreach (var (n, h, w, num) in new[] { ("codigo", "Código", 80, false), ("nombre", "Producto", 240, false), ("cant", "Cantidad", 70, true), ("costo", "Costo unit.", 90, true), ("sub", "Subtotal", 100, true) })
        {
            var c = new DataGridViewTextBoxColumn { Name = n, HeaderText = h, FillWeight = w };
            if (num) { c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight; }
            _grid.Columns.Add(c);
        }

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(0, 8, 0, 0) };
        var quitar = Ui.Btn("Quitar línea", Theme.Danger, 120);
        quitar.Click += (_, _) => { if (_grid.CurrentRow != null && _grid.CurrentRow.Index < _lines.Count) { _lines.RemoveAt(_grid.CurrentRow.Index); RefreshLines(); } };
        var guardar = Ui.Btn("Guardar compra", Theme.Success, 170, 40);
        guardar.Click += (_, _) => Save();
        _total.Margin = new Padding(24, 10, 0, 0);
        bottom.Controls.AddRange(new Control[] { quitar, guardar, _total });

        var surface = Ui.Surface(_grid, 4);
        page.Controls.Add(surface);
        page.Controls.Add(bottom);
        page.Controls.Add(bar2);
        page.Controls.Add(bar1);
        surface.BringToFront();
        return page;
    }

    Panel BuildHistoryTab()
    {
        var page = new Panel { BackColor = Theme.Background };
        var bar = Ui.Toolbar();
        var buscar = Ui.Btn("Buscar", Theme.Primary, 90);
        buscar.Click += (_, _) => LoadHistory();
        var detalle = Ui.GhostBtn("Ver detalle", 110);
        detalle.Click += (_, _) => ShowDetail();
        bar.Controls.AddRange(new Control[] { Ui.Lbl("Desde:"), _desde, Ui.Lbl("Hasta:"), _hasta, buscar, detalle });
        var surface = Ui.Surface(_hist, 4);
        page.Controls.Add(surface);
        page.Controls.Add(bar);
        surface.BringToFront();
        _hist.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowDetail(); };
        return page;
    }

    void LoadCombos()
    {
        Ui.BindCombo(_proveedor, Db.Query("SELECT id, nombre FROM proveedores WHERE activo=1 ORDER BY nombre"));
        Ui.BindCombo(_producto, Db.Query("""
            SELECT id, codigo, nombre, precio_compra, codigo || '  ·  ' || nombre AS display
            FROM productos WHERE activo=1 ORDER BY nombre
            """), "display");
        _producto.SelectedIndex = -1;
        _producto.Text = "";
    }

    void AddLine()
    {
        if (_producto.SelectedItem is not DataRowView r || (string)r["display"] != _producto.Text)
        {
            Ui.Warn("Seleccione un producto de la lista.");
            return;
        }
        if (_costo.Value <= 0) { Ui.Warn("Indique el costo unitario."); return; }
        long id = (long)r["id"];
        var line = _lines.FirstOrDefault(l => l.ProductoId == id);
        if (line == null)
            _lines.Add(new Line { ProductoId = id, Codigo = (string)r["codigo"], Nombre = (string)r["nombre"], Cantidad = (int)_cant.Value, Costo = _costo.Value });
        else
        {
            line.Cantidad += (int)_cant.Value;
            line.Costo = _costo.Value;
        }
        _producto.SelectedIndex = -1;
        _producto.Text = "";
        _cant.Value = 1;
        _costo.Value = 0;
        RefreshLines();
        _producto.Focus();
    }

    void RefreshLines()
    {
        _grid.Rows.Clear();
        foreach (var l in _lines)
            _grid.Rows.Add(l.Codigo, l.Nombre, l.Cantidad, Fmt.N2(l.Costo), Fmt.N2(l.Subtotal));
        _total.Text = "Total: " + Fmt.Money(_lines.Sum(l => l.Subtotal));
    }

    void Save()
    {
        if (_proveedor.SelectedValue == null) { Ui.Warn("Seleccione el proveedor."); return; }
        if (_lines.Count == 0) { Ui.Warn("Agregue al menos un producto."); return; }
        var total = _lines.Sum(l => l.Subtotal);
        if (!Ui.Confirm($"¿Registrar la compra por {Fmt.Money(total)}?\nSe sumarán las cantidades al inventario.")) return;

        try
        {
            long compraId = 0;
            Db.Tx((c, tx) =>
            {
                compraId = Db.Insert(c, tx, "INSERT INTO compras(fecha, proveedor_id, usuario_id, documento, total) VALUES(@f,@p,@u,@d,@t)",
                    "@f", DateTime.Now, "@p", Convert.ToInt64(_proveedor.SelectedValue), "@u", Session.UserId,
                    "@d", _documento.Text.Trim(), "@t", total);
                foreach (var l in _lines)
                {
                    Db.Exec(c, tx, "INSERT INTO compra_detalle(compra_id, producto_id, cantidad, costo, subtotal) VALUES(@c,@p,@q,@co,@s)",
                        "@c", compraId, "@p", l.ProductoId, "@q", l.Cantidad, "@co", l.Costo, "@s", l.Subtotal);
                    Db.Exec(c, tx, "UPDATE productos SET precio_compra=@co WHERE id=@p", "@co", l.Costo, "@p", l.ProductoId);
                    Inventory.Move(c, tx, l.ProductoId, l.Cantidad, "Entrada", $"Compra #{compraId}");
                }
                Audit.Log(c, tx, "Compra registrada", $"Compra #{compraId} · {_proveedor.Text} · {Fmt.Money(total)}");
            });
            Ui.Toast($"Compra #{compraId} registrada. Inventario actualizado.");
            _lines.Clear();
            _documento.Clear();
            RefreshLines();
            LoadCombos();
        }
        catch (Exception ex) { Ui.Error("No se pudo registrar la compra:\n" + ex.Message); }
    }

    void LoadHistory()
    {
        Ui.Bind(_hist, Db.Query("""
            SELECT co.id, co.id AS "Compra #", co.fecha AS "Fecha", p.nombre AS "Proveedor", IFNULL(co.documento,'') AS "Documento",
                   u.nombre AS "Registrada por", (SELECT SUM(cantidad) FROM compra_detalle d WHERE d.compra_id=co.id) AS "Unidades",
                   co.total AS "Total"
            FROM compras co JOIN proveedores p ON p.id=co.proveedor_id JOIN usuarios u ON u.id=co.usuario_id
            WHERE co.fecha BETWEEN @d1 AND @d2 ORDER BY co.id DESC
            """, "@d1", Fmt.DayStart(_desde.Value), "@d2", Fmt.DayEnd(_hasta.Value)));
    }

    void ShowDetail()
    {
        var r = Ui.SelectedRow(_hist);
        if (r == null) { Ui.Warn("Seleccione una compra."); return; }
        var dt = Db.Query("""
            SELECT p.codigo AS "Código", p.nombre AS "Producto", d.cantidad AS "Cantidad", d.costo AS "Costo", d.subtotal AS "Subtotal"
            FROM compra_detalle d JOIN productos p ON p.id=d.producto_id WHERE d.compra_id=@id
            """, "@id", r["id"]);
        Ui.ShowTable("Detalle de compra", $"Compra #{r["id"]} · {r["Proveedor"]} · {r["Fecha"]} · Total {Fmt.Money(Convert.ToDecimal(r["Total"]))}", dt);
    }
}
