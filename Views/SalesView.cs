namespace SistemaVentas;

/// <summary>Punto de venta: carrito, descuentos, ITBIS, NCF, cobro y factura.</summary>
public class SalesView : ViewBase, IPendingWork
{
    readonly List<CartLine> _cart = new();
    readonly ComboBox _cliente = Ui.Combo(260, editable: true);
    readonly ComboBox _comprobante = Ui.Combo(230);
    readonly ComboBox _producto = Ui.Combo(300, editable: true);
    readonly NumericUpDown _cant = Ui.Num(0, 100_000, 70, 1);
    readonly NumericUpDown _desc = Ui.Num(2, 100, 75);
    readonly Label _stockInfo = Ui.Lbl("", 9.5f, false, Theme.Muted);
    readonly DataGridView _grid = Ui.Grid();
    readonly Panel _cashBanner = new() { Dock = DockStyle.Top, Height = 44, Visible = false };

    readonly NumericUpDown _descGeneral = Ui.Num(2, 100, 120);
    readonly ComboBox _pago = Ui.Combo(170);
    readonly NumericUpDown _recibido = Ui.Num(2, width: 170);
    readonly Label _lSubtotal = TotalLabel(), _lDescuento = TotalLabel(), _lItbis = TotalLabel(), _lTotal = TotalLabel(18), _lCambio = TotalLabel(12);
    readonly Label _lItbisTitle = Ui.Lbl("ITBIS");
    readonly Label _lItems = Ui.Lbl("", 9, false, Theme.Muted);

    DataTable _productos;
    SaleTotals _totals = new();
    readonly decimal _itbisPct = AppSettings.ItbisPct;
    readonly bool _usarNcf = NcfService.Enabled;
    readonly bool _requiereCaja = AppSettings.Flag("requerir_caja", true);

    public bool HasPendingWork => _cart.Count > 0;

    static Label TotalLabel(float size = 11) =>
        new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = Ui.F(size, FontStyle.Bold), ForeColor = Theme.Text };

    public SalesView() : base("Registrar venta", "F3 buscar producto · F4 cliente · Enter agregar · Supr quitar · F12 cobrar")
    {
        HeaderGhostButton("Cancelar venta", () => { if (_cart.Count == 0 || Ui.Confirm("¿Descartar la venta actual?")) ResetSale(); }, 140);

        // ---------- Panel derecho: totales y cobro ----------
        var right = new Panel { Dock = DockStyle.Right, Width = 340, BackColor = Theme.Surface, Padding = new Padding(16, 10, 16, 12) };
        var tl = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        void Row(Control a, Control b, int h = 30)
        {
            tl.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            a.Dock = DockStyle.Fill; b.Dock = DockStyle.Fill;
            if (a is Label la) la.TextAlign = ContentAlignment.MiddleLeft;
            tl.Controls.Add(a); tl.Controls.Add(b);
        }
        var resumen = Ui.Lbl("Resumen de la venta", 12, true);
        tl.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        tl.Controls.Add(resumen); tl.SetColumnSpan(resumen, 2);
        tl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tl.Controls.Add(_lItems); tl.SetColumnSpan(_lItems, 2);
        _lItems.Margin = new Padding(0);
        Row(Ui.Lbl("Subtotal"), _lSubtotal);
        Row(Ui.Lbl("Descuentos"), _lDescuento);
        _lDescuento.ForeColor = Theme.DangerText;
        Row(_lItbisTitle, _lItbis);
        var sep = new Panel { Height = 2, BackColor = Theme.Border, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 8) };
        tl.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        tl.Controls.Add(sep); tl.SetColumnSpan(sep, 2);
        Row(Ui.Lbl("TOTAL", 14, true), _lTotal, 42);
        _lTotal.ForeColor = Theme.PrimaryText;
        tl.RowStyles.Add(new RowStyle(SizeType.Absolute, 12)); tl.Controls.Add(new Label()); tl.Controls.Add(new Label());
        Row(Ui.Lbl("Desc. general %"), _descGeneral, 36);
        Row(Ui.Lbl("Forma de pago"), _pago, 36);
        Row(Ui.Lbl("Monto recibido"), _recibido, 36);
        Row(Ui.Lbl("Cambio", 11, true), _lCambio, 34);

        var cobrar = Ui.Btn("COBRAR  (F12)", Theme.Success, 300, 50);
        cobrar.Dock = DockStyle.Bottom;
        cobrar.Font = Ui.F(14, FontStyle.Bold);
        cobrar.Click += (_, _) => Cobrar();
        right.Controls.Add(tl);
        right.Controls.Add(cobrar);

        _pago.Items.AddRange(new object[] { "Efectivo", "Tarjeta", "Transferencia" });
        _pago.SelectedIndex = 0;
        _pago.SelectedIndexChanged += (_, _) => { _recibido.Enabled = IsCash; UpdateTotals(); };
        _descGeneral.ValueChanged += (_, _) => RefreshCart();
        _recibido.ValueChanged += (_, _) => UpdateTotals();

        // ---------- Aviso de caja cerrada ----------
        _cashBanner.BackColor = Theme.RowWarning;
        _cashBanner.Padding = new Padding(12, 0, 8, 0);
        var bannerText = new Label
        {
            Text = Session.Can("caja") ? "La caja está cerrada. Ábrala con su fondo inicial para poder cobrar."
                                       : "No tiene una caja abierta y su rol no puede abrirla. Contacte a un supervisor.",
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Ui.F(10, FontStyle.Bold), ForeColor = Theme.WarningText,
        };
        _cashBanner.Controls.Add(bannerText);
        if (Session.Can("caja"))
        {
            var openBtn = Ui.Btn("Abrir caja", Theme.Warning, 120, 32);
            openBtn.Dock = DockStyle.Right;
            openBtn.Click += (_, _) => OpenCash();
            _cashBanner.Controls.Add(openBtn);
        }

        // ---------- Panel izquierdo: cliente, producto y carrito ----------
        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 16, 0) };

        var barCliente = Ui.Toolbar();
        var nuevoCli = Ui.GhostBtn("+ Cliente", 90);
        nuevoCli.Click += (_, _) => NewClient();
        barCliente.Controls.AddRange(new Control[] { Ui.Lbl("Cliente:", 10, true), _cliente, nuevoCli });
        if (_usarNcf) barCliente.Controls.AddRange(new Control[] { Ui.Lbl("Comprobante:", 10, true), _comprobante });

        var barProd = Ui.Toolbar();
        var buscar = Ui.GhostBtn("Buscar (F3)", 105);
        buscar.Click += (_, _) => SearchProduct();
        var add = Ui.Btn("Agregar", Theme.Primary, 90);
        add.Click += (_, _) => AddFromInput();
        barProd.Controls.AddRange(new Control[] { Ui.Lbl("Producto:", 10, true), _producto, buscar, Ui.Lbl("Cant."), _cant, Ui.Lbl("Desc.%"), _desc, add, _stockInfo });
        _cant.Value = 1;

        var barCart = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 6, 0, 0) };
        var quitar = Ui.Btn("Quitar (Supr)", Theme.Danger, 130);
        quitar.Click += (_, _) => RemoveSelected();
        var hint = Ui.Lbl("Edite Cant. y Desc.% directamente en la tabla.", 9, false, Theme.Muted);
        barCart.Controls.Add(quitar);
        barCart.Controls.Add(hint);

        SetupGrid();
        var surface = Ui.Surface(_grid, 4);
        left.Controls.Add(surface);
        left.Controls.Add(barCart);
        left.Controls.Add(barProd);
        left.Controls.Add(barCliente);
        surface.BringToFront();

        Body.Controls.Add(left);
        Body.Controls.Add(right);
        Body.Controls.Add(_cashBanner);
        left.BringToFront();

        _producto.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddFromInput(); }
        };
        _producto.SelectedIndexChanged += (_, _) => ShowStock();
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete && !_grid.IsCurrentCellInEditMode) { e.Handled = true; RemoveSelected(); } };

        Load += (_, _) =>
        {
            LoadClients();
            LoadProducts();
            if (_usarNcf)
            {
                Ui.BindCombo(_comprobante, NcfService.Active(), "nombre", "tipo");
                if (_comprobante.Items.Count > 0) _comprobante.SelectedIndex = 0;
            }
            RefreshCart();
            UpdateCashBanner();
            _producto.Focus();
        };
    }

    bool IsCash => (string)_pago.SelectedItem == "Efectivo";
    long? CajaId => CashService.CurrentId(Session.UserId);

    void UpdateCashBanner() => _cashBanner.Visible = _requiereCaja && CajaId == null;

    bool OpenCash()
    {
        var fondo = Ui.PromptAmount("Abrir caja", "Fondo inicial (efectivo en la gaveta):");
        if (fondo == null) return false;
        try
        {
            var id = CashService.Open(fondo.Value);
            Ui.Toast($"Caja #{id} abierta con {Fmt.Money(fondo.Value)}.");
            UpdateCashBanner();
            return true;
        }
        catch (Exception ex) { Ui.Warn(ex.Message); return false; }
    }

    void SetupGrid()
    {
        _grid.ReadOnly = false;
        _grid.AutoGenerateColumns = false;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(2, 0, 2, 0);
        _grid.DefaultCellStyle.Padding = new Padding(2, 0, 2, 0);
        _grid.ScrollBars = ScrollBars.Both;
        void Col(string name, string header, float weight, bool editable = false, bool numeric = true)
        {
            var c = new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = header, FillWeight = weight, MinimumWidth = (int)weight, ReadOnly = !editable,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            };
            if (numeric)
            {
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            if (editable) c.DefaultCellStyle.BackColor = Theme.EditableCell;
            _grid.Columns.Add(c);
        }
        Col("codigo", "Código", 64, numeric: false);
        Col("nombre", "Producto", 150, numeric: false);
        Col("cantidad", "Cant.", 50, editable: true);
        Col("precio", "Precio", 70);
        Col("descpct", "Desc.%", 56, editable: true);
        Col("descuento", "Desc.", 62);
        Col("itbis", "ITBIS", 62);
        Col("total", "Total", 76);
        _grid.CellEndEdit += (_, e) => OnCellEdited(e.RowIndex, e.ColumnIndex);
        _grid.DataError += (_, e) => e.ThrowException = false;
    }

    void LoadClients(long? select = null)
    {
        var dt = Db.Query("""
            SELECT id, nombre || CASE WHEN IFNULL(documento,'')<>'' THEN ' · ' || documento ELSE '' END AS nombre
            FROM clientes WHERE activo=1 ORDER BY id=1 DESC, nombre
            """);
        Ui.BindCombo(_cliente, dt);
        _cliente.SelectedValue = select ?? 1L;
    }

    void LoadProducts()
    {
        _productos = Db.Query("""
            SELECT p.id, p.codigo, p.nombre, p.precio_venta, p.precio_compra, p.stock, p.aplica_itbis,
                   IFNULL(c.nombre,'') AS categoria, p.codigo || '  ·  ' || p.nombre AS display
            FROM productos p LEFT JOIN categorias c ON c.id=p.categoria_id WHERE p.activo=1 ORDER BY p.nombre
            """);
        Ui.BindCombo(_producto, _productos, "display");
        _producto.SelectedIndex = -1;
        _producto.Text = "";
        _stockInfo.Text = "";
    }

    void ShowStock()
    {
        if (_producto.SelectedItem is DataRowView r)
        {
            var stock = Convert.ToInt32(r["stock"]);
            _stockInfo.Text = $"Precio: {Fmt.Money(Convert.ToDecimal(r["precio_venta"]))}  ·  Disponible: {stock}";
            _stockInfo.ForeColor = stock <= 0 ? Theme.DangerText : Theme.Muted;
        }
    }

    void SearchProduct()
    {
        using var dlg = new ProductSearchDialog(_productos, _producto.Text.Trim());
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK && dlg.Selected != null)
            AddProduct(dlg.Selected, (int)_cant.Value, _desc.Value);
    }

    DataRow FindProduct()
    {
        var text = _producto.Text.Trim();
        if (text.Length == 0) { SearchProduct(); return null; }
        // 1) Código exacto (lector de código de barras)
        var exact = _productos.Rows.Cast<DataRow>().FirstOrDefault(r => string.Equals((string)r["codigo"], text, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;
        // 2) Elemento seleccionado en la lista
        if (_producto.SelectedItem is DataRowView sel && (string)sel["display"] == text) return sel.Row;
        // 3) Coincidencia única; si hay varias, abrir el buscador
        var matches = _productos.Rows.Cast<DataRow>()
            .Where(r => ((string)r["display"]).Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 1) return matches[0];
        if (matches.Count > 1) { SearchProduct(); return null; }
        Ui.Warn($"No se encontró el producto \"{text}\".");
        return null;
    }

    void AddFromInput()
    {
        var p = FindProduct();
        if (p != null) AddProduct(p, (int)_cant.Value, _desc.Value);
    }

    void AddProduct(DataRow p, int qty, decimal desc)
    {
        long id = (long)p["id"];
        int stock = Convert.ToInt32(p["stock"]);
        var line = _cart.FirstOrDefault(l => l.ProductoId == id);
        int newQty = (line?.Cantidad ?? 0) + qty;
        if (newQty > stock)
        {
            Ui.Warn($"Stock insuficiente para \"{p["nombre"]}\".\nDisponible: {stock}" + (line != null ? $", ya en la venta: {line.Cantidad}." : "."));
            return;
        }
        if (line == null)
        {
            _cart.Add(new CartLine
            {
                ProductoId = id, Codigo = (string)p["codigo"], Nombre = (string)p["nombre"], Cantidad = qty,
                Precio = Convert.ToDecimal(p["precio_venta"]), Costo = Convert.ToDecimal(p["precio_compra"]),
                DescuentoPct = desc, AplicaItbis = Convert.ToInt64(p["aplica_itbis"]) == 1, StockDisponible = stock,
            });
        }
        else
        {
            line.Cantidad = newQty;
            if (desc > 0) line.DescuentoPct = desc;
        }
        _producto.SelectedIndex = -1;
        _producto.Text = "";
        _cant.Value = 1;
        _desc.Value = 0;
        _stockInfo.Text = "";
        RefreshCart();
        if (_grid.Rows.Count > 0)
        {
            int idx = _cart.FindIndex(l => l.ProductoId == id);
            if (idx >= 0) _grid.CurrentCell = _grid.Rows[idx].Cells[1];
        }
        _producto.Focus();
    }

    void OnCellEdited(int row, int col)
    {
        if (row < 0 || row >= _cart.Count) return;
        var line = _cart[row];
        var name = _grid.Columns[col].Name;
        var raw = Convert.ToString(_grid.Rows[row].Cells[col].Value)?.Replace("%", "").Trim();
        if (name == "cantidad")
        {
            if (!int.TryParse(raw, out var q) || q < 1) Ui.Warn("La cantidad debe ser un número entero mayor que cero.");
            else if (q > line.StockDisponible) Ui.Warn($"Stock insuficiente. Disponible: {line.StockDisponible}.");
            else line.Cantidad = q;
        }
        else if (name == "descpct")
        {
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out var d) &&
                !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out d) || d < 0 || d > 100)
                Ui.Warn("El descuento debe estar entre 0 y 100.");
            else line.DescuentoPct = d;
        }
        BeginInvoke((Action)RefreshCart);
    }

    void RemoveSelected()
    {
        if (_grid.CurrentRow == null || _grid.CurrentRow.Index >= _cart.Count) return;
        _cart.RemoveAt(_grid.CurrentRow.Index);
        RefreshCart();
    }

    void RefreshCart()
    {
        _totals = TaxCalculator.Calculate(_cart, _descGeneral.Value, _itbisPct);
        _grid.Rows.Clear();
        foreach (var l in _cart)
            _grid.Rows.Add(l.Codigo, l.Nombre, l.Cantidad, Fmt.N2(l.Precio), l.DescuentoPct.ToString("0.##"),
                Fmt.N2(l.DescuentoTotal), l.AplicaItbis ? Fmt.N2(l.Itbis) : "Exento", Fmt.N2(l.Total));
        int unidades = _cart.Sum(l => l.Cantidad);
        _lItems.Text = _cart.Count == 0 ? "Sin productos" : $"{_cart.Count} producto(s) · {unidades} unidad(es)";
        UpdateTotals();
    }

    void UpdateTotals()
    {
        _lItbisTitle.Text = $"ITBIS ({_itbisPct:0.##}%)";
        _lSubtotal.Text = Fmt.Money(_totals.Subtotal);
        _lDescuento.Text = Fmt.Money(-_totals.Descuento);
        _lItbis.Text = Fmt.Money(_totals.Itbis);
        _lTotal.Text = Fmt.Money(_totals.Total);
        if (IsCash)
        {
            var cambio = _recibido.Value - _totals.Total;
            _lCambio.Text = _recibido.Value == 0 ? "—" : cambio >= 0 ? Fmt.Money(cambio) : "Falta " + Fmt.Money(-cambio);
            _lCambio.ForeColor = cambio >= 0 ? Theme.SuccessText : Theme.DangerText;
        }
        else
        {
            _lCambio.Text = "—";
            _lCambio.ForeColor = Theme.Muted;
        }
    }

    void NewClient()
    {
        using var dlg = new EditDialog(Catalogs.Clientes(), null);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) LoadClients(dlg.SavedId);
    }

    void ResetSale()
    {
        _cart.Clear();
        _descGeneral.Value = 0;
        _recibido.Value = 0;
        _pago.SelectedIndex = 0;
        if (_comprobante.Items.Count > 0) _comprobante.SelectedIndex = 0;
        LoadClients();
        LoadProducts();
        RefreshCart();
        UpdateCashBanner();
        _producto.Focus();
    }

    void Cobrar()
    {
        if (_cart.Count == 0) { Ui.Warn("Agregue al menos un producto a la venta."); return; }
        if (_cliente.SelectedValue == null) { Ui.Warn("Seleccione un cliente de la lista."); return; }

        var cajaId = CajaId;
        if (_requiereCaja && cajaId == null)
        {
            if (!Session.Can("caja")) { Ui.Warn("Debe haber una caja abierta para cobrar. Contacte a un supervisor."); return; }
            if (!Ui.Confirm("La caja está cerrada. ¿Desea abrirla ahora?") || !OpenCash()) return;
            cajaId = CajaId;
        }

        var t = _totals;
        var metodo = (string)_pago.SelectedItem;
        decimal recibido = IsCash ? _recibido.Value : t.Total;
        if (IsCash && recibido == 0) recibido = t.Total; // pago exacto
        if (IsCash && recibido < t.Total)
        {
            Ui.Warn($"El monto recibido ({Fmt.Money(recibido)}) es menor que el total ({Fmt.Money(t.Total)}).");
            _recibido.Focus();
            return;
        }
        decimal cambio = recibido - t.Total;
        string tipoNcf = _usarNcf ? _comprobante.SelectedValue as string : null;
        if (!Ui.Confirm($"¿Confirmar la venta?\n\nTotal: {Fmt.Money(t.Total)}\nForma de pago: {metodo}" +
                        (tipoNcf != null ? $"\nComprobante: {_comprobante.Text}" : "") +
                        (IsCash ? $"\nRecibido: {Fmt.Money(recibido)}\nCambio: {Fmt.Money(cambio)}" : ""))) return;

        SaleResult res;
        try
        {
            res = SalesService.Register(_cart, Convert.ToInt64(_cliente.SelectedValue), metodo, _descGeneral.Value, _itbisPct,
                recibido, tipoNcf, cajaId);
        }
        catch (Exception ex)
        {
            Ui.Error("No se pudo registrar la venta. No se guardó ningún cambio.\n\n" + ex.Message);
            LoadProducts();
            return;
        }

        string pdf = null;
        try { pdf = InvoicePdf.Generate(res.Id); }
        catch (Exception ex) { Ui.Error($"La venta {res.Numero} se registró, pero no se pudo generar la factura:\n{ex.Message}"); }

        _cart.Clear(); // la venta ya está guardada
        if (res.AvisoNcf != null) Ui.Toast(res.AvisoNcf, MsgKind.Warning);
        if (pdf != null &&
            Ui.Confirm($"Venta {res.Numero} registrada." + (res.Ncf != null ? $"\nNCF: {res.Ncf}" : "") +
                       (IsCash ? $"\n\nCambio a entregar: {Fmt.Money(cambio)}" : "") + "\n\n¿Desea abrir la factura para imprimir?"))
            Ui.OpenFile(pdf);

        ResetSale();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F12: Cobrar(); return true;
            case Keys.F3: SearchProduct(); return true;
            case Keys.F4: _cliente.Focus(); _cliente.DroppedDown = true; return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

/// <summary>Buscador de productos con filtro instantáneo.</summary>
public class ProductSearchDialog : Form
{
    readonly DataView _view;
    readonly DataGridView _grid = Ui.Grid();
    readonly TextBox _q = Ui.Txt(560);
    public DataRow Selected { get; private set; }

    public ProductSearchDialog(DataTable productos, string initial)
    {
        Text = "Buscar producto";
        Size = new Size(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Ui.StyleForm(this);
        Padding = new Padding(16);

        _view = new DataView(productos);
        var top = Ui.Toolbar();
        _q.Font = Ui.F(12);
        _q.PlaceholderText = "Escriba código, nombre o categoría…";
        top.Controls.Add(_q);
        var hint = Ui.Lbl("↑↓ para moverse · Enter para agregar · Esc para cerrar", 9, false, Theme.Muted);
        hint.Dock = DockStyle.Bottom;
        var surface = Ui.Surface(_grid, 4);
        Controls.Add(surface);
        Controls.Add(top);
        Controls.Add(hint);
        surface.BringToFront();

        _q.Text = initial;
        _q.TextChanged += (_, _) => Filter();
        _q.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Down or Keys.Up && _grid.Rows.Count > 0)
            {
                int i = _grid.CurrentRow?.Index ?? 0;
                i = Math.Clamp(i + (e.KeyCode == Keys.Down ? 1 : -1), 0, _grid.Rows.Count - 1);
                _grid.CurrentCell = _grid.Rows[i].Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                e.Handled = true;
            }
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Accept(); }
        };
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; Accept(); } };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Accept(); };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        Load += (_, _) =>
        {
            Filter();
            _q.Focus();
            _q.SelectionStart = _q.Text.Length;
        };
    }

    void Filter()
    {
        var t = new string(_q.Text.Where(ch => ch is not ('\'' or '[' or ']' or '%' or '*')).ToArray()).Trim();
        _view.RowFilter = t == "" ? "" : $"display LIKE '%{t}%' OR categoria LIKE '%{t}%'";
        _grid.DataSource = _view;
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.Visible = c.Name is "codigo" or "nombre" or "categoria" or "precio_venta" or "stock";
            c.HeaderText = c.Name switch { "codigo" => "Código", "nombre" => "Producto", "categoria" => "Categoría", "precio_venta" => "Precio", "stock" => "Stock", _ => c.HeaderText };
            if (c.Name == "precio_venta") { c.DefaultCellStyle.Format = "N2"; c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; }
            if (c.Name == "stock") c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            if (c.Name == "nombre") c.FillWeight = 220;
        }
    }

    void Accept()
    {
        if (_grid.CurrentRow?.DataBoundItem is DataRowView v)
        {
            if (Convert.ToInt32(v["stock"]) <= 0) { Ui.Warn("Ese producto está agotado."); return; }
            Selected = v.Row;
            DialogResult = DialogResult.OK;
        }
    }
}
