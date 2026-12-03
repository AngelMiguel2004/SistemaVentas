namespace SistemaVentas;

/// <summary>Pantallas con trabajo sin guardar (ej. una venta en curso).</summary>
public interface IPendingWork
{
    bool HasPendingWork { get; }
}

public class MainForm : Form
{
    record MenuDef(string Key, string Text, string Glyph, string Section, Func<Control> Create);

    static List<MenuDef> MenuItems() => new()
    {
        new("dashboard", "Dashboard", "", null, () => new DashboardView()),
        new("ventas", "Registrar venta  (F2)", "", "VENTAS", () => new SalesView()),
        new("caja", "Caja", "", "VENTAS", () => new CashView()),
        new("historial", "Historial de ventas", "", "VENTAS", () => new SalesHistoryView()),
        new("clientes", "Clientes", "", "VENTAS", () => new CrudView(Catalogs.Clientes())),
        new("productos", "Productos", "", "INVENTARIO", () => new CrudView(Catalogs.Productos())),
        new("categorias", "Categorías", "", "INVENTARIO", () => new CrudView(Catalogs.Categorias())),
        new("proveedores", "Proveedores", "", "INVENTARIO", () => new CrudView(Catalogs.Proveedores())),
        new("compras", "Compras", "", "INVENTARIO", () => new PurchasesView()),
        new("inventario", "Existencias y kardex", "", "INVENTARIO", () => new InventoryView()),
        new("reportes", "Reportes", "", "ADMINISTRACIÓN", () => new ReportsView()),
        new("usuarios", "Usuarios", "", "ADMINISTRACIÓN", () => new CrudView(Catalogs.Usuarios())),
        new("roles", "Roles y permisos", "", "ADMINISTRACIÓN", () => new RolesView()),
        new("auditoria", "Bitácora de auditoría", "", "ADMINISTRACIÓN", () => new AuditView()),
        new("configuracion", "Configuración", "", "ADMINISTRACIÓN", () => new SettingsView()),
    };

    public bool LogoutRequested { get; private set; }
    public bool RestartRequested { get; private set; }
    public string CurrentKey => _current;
    public IEnumerable<string> ModuleKeys => _menu.Select(m => m.Key);
    public Control CurrentView => _content.Controls.Count > 0 ? _content.Controls[0] : null;

    readonly Panel _content;
    readonly Dictionary<string, NavButton> _buttons = new();
    readonly List<MenuDef> _menu;
    readonly ToolStripStatusLabel _cashStatus = new() { Font = Ui.F(9, FontStyle.Bold) };
    string _current;
    bool _closingConfirmed;

    public MainForm(string startModule = null)
    {
        Text = $"{Ui.AppName} · {AppSettings.Get("empresa_nombre")}";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1100, 640);
        KeyPreview = true;
        Ui.StyleForm(this);

        _menu = MenuItems().Where(m => Session.Can(m.Key)).ToList();

        // ----- Barra lateral -----
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Theme.Sidebar };

        var top = new Panel { Dock = DockStyle.Top, Height = 118 };
        var brandIcon = new Label { Text = "", Font = new Font(Ui.IconFont, 13), ForeColor = Color.FromArgb(96, 165, 250), AutoSize = true, Location = new Point(16, 15) };
        var logo = Ui.Lbl("SISTEMA DE VENTAS", 10.5f, true, Color.White); logo.Location = new Point(42, 12);
        var avatar = new CircleIcon(Session.Initials, Theme.Primary) { Location = new Point(16, 46), Size = new Size(34, 34) };
        var user = new Label
        {
            Text = Session.Nombre, AutoSize = false, AutoEllipsis = true, Size = new Size(156, 18), Location = new Point(58, 46),
            Font = Ui.F(9.5f, FontStyle.Bold), ForeColor = Color.White,
        };
        var role = new Label
        {
            Text = Session.Rol, AutoSize = false, AutoEllipsis = true, Size = new Size(156, 16), Location = new Point(58, 64),
            Font = Ui.F(8.5f), ForeColor = Theme.SidebarText,
        };
        var tips = new ToolTip();
        var themeBtn = IconButton(Theme.Dark ? "" : "", 36);
        tips.SetToolTip(themeBtn, Theme.Dark ? "Cambiar a tema claro" : "Cambiar a tema oscuro");
        themeBtn.Location = new Point(12, 84);
        themeBtn.Click += (_, _) => ToggleTheme();
        var pwdBtn = IconButton("", 36);
        tips.SetToolTip(pwdBtn, "Cambiar contraseña");
        pwdBtn.Location = new Point(50, 84);
        pwdBtn.Click += (_, _) => { using var d = new ChangePasswordDialog(); d.ShowDialog(this); };
        var logoutBtn = IconButton("Cerrar sesión", 118);
        logoutBtn.Font = Ui.F(9, FontStyle.Bold);
        logoutBtn.ForeColor = Color.FromArgb(252, 165, 165);
        logoutBtn.Location = new Point(90, 84);
        logoutBtn.Click += (_, _) => Logout();
        var sep = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.SidebarHover };
        top.Controls.AddRange(new Control[] { brandIcon, logo, avatar, user, role, themeBtn, pwdBtn, logoutBtn, sep });

        var nav = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 6, 0, 0) };
        string section = null;
        foreach (var m in _menu)
        {
            if (m.Section != null && m.Section != section)
            {
                section = m.Section;
                var sl = Ui.Lbl(section, 7.5f, true, Theme.SidebarMuted);
                sl.Margin = new Padding(18, 8, 0, 2);
                nav.Controls.Add(sl);
            }
            var b = new NavButton(m.Text, m.Glyph, 32);
            b.Click += (_, _) => Navigate(m.Key);
            _buttons[m.Key] = b;
            nav.Controls.Add(b);
        }
        nav.ClientSizeChanged += (_, _) => { foreach (var b in _buttons.Values) b.Width = nav.ClientSize.Width; };

        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(top);
        nav.BringToFront();

        // ----- Barra de estado -----
        var status = new StatusStrip { BackColor = Theme.Surface, ForeColor = Theme.Muted, SizingGrip = false, RenderMode = ToolStripRenderMode.ManagerRenderMode };
        status.Renderer = new ToolStripProfessionalRenderer(new FlatColors());
        var clock = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleRight, ForeColor = Theme.Muted };
        status.Items.Add(_cashStatus);
        status.Items.Add(new ToolStripStatusLabel($"   {Session.Nombre} ({Session.Rol})") { ForeColor = Theme.Muted });
        status.Items.Add(clock);
        status.Items.Add(new ToolStripStatusLabel($"   v{Program.Version}") { ForeColor = Theme.Muted });
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => clock.Text = DateTime.Now.ToString("dddd dd 'de' MMMM yyyy  ·  hh:mm:ss tt", Fmt.Es);
        timer.Start();

        _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
        Controls.Add(_content);
        Controls.Add(sidebar);
        Controls.Add(status);
        _content.BringToFront();

        CashService.Changed += UpdateCashStatus;
        FormClosed += (_, _) => { timer.Dispose(); CashService.Changed -= UpdateCashStatus; };
        FormClosing += OnClosingCheck;

        Load += (_, _) =>
        {
            UpdateCashStatus();
            if (_menu.Count == 0)
                Ui.Warn("Su rol no tiene módulos asignados. Contacte al administrador.");
            else
                Navigate(startModule != null && _menu.Any(m => m.Key == startModule) ? startModule
                    : _menu.Any(m => m.Key == "dashboard") ? "dashboard" : _menu[0].Key, force: true);
        };
    }

    static Button IconButton(string glyph, int width)
    {
        var b = new Button
        {
            Text = glyph, Width = width, Height = 28, FlatStyle = FlatStyle.Flat, Font = new Font(Ui.IconFont, 10.5f),
            BackColor = Theme.Sidebar, ForeColor = Theme.SidebarText, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
            TabStop = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.BorderColor = Theme.Sidebar;
        b.FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
        return b;
    }

    class FlatColors : ProfessionalColorTable
    {
        public override Color StatusStripGradientBegin => Theme.Surface;
        public override Color StatusStripGradientEnd => Theme.Surface;
        public override Color StatusStripBorder => Theme.Border;
    }

    void UpdateCashStatus()
    {
        if (!Session.Can("caja") && !Session.Can("ventas")) { _cashStatus.Text = ""; return; }
        var id = CashService.CurrentId(Session.UserId);
        if (id != null)
        {
            var apertura = DateTime.Parse(Convert.ToString(Db.Scalar("SELECT apertura FROM cajas WHERE id=@id", "@id", id.Value)), CultureInfo.InvariantCulture);
            _cashStatus.Text = $"●  Caja #{id} abierta desde {apertura:hh:mm tt}";
            _cashStatus.ForeColor = Theme.SuccessText;
        }
        else
        {
            _cashStatus.Text = "●  Caja cerrada";
            _cashStatus.ForeColor = Theme.WarningText;
        }
    }

    bool ConfirmLeave()
    {
        if (CurrentView is IPendingWork p && p.HasPendingWork)
            return Ui.Confirm("Hay una operación en curso que no se ha guardado.\n¿Desea descartarla?");
        return true;
    }

    public void Navigate(string key, bool force = false)
    {
        var def = _menu.FirstOrDefault(m => m.Key == key);
        if (def == null) return;
        if (!force && !ConfirmLeave()) return;

        Control view;
        try
        {
            Cursor = Cursors.WaitCursor;
            view = def.Create();
        }
        catch (Exception ex)
        {
            Ui.Error("No se pudo abrir el módulo:\n" + ex.Message);
            return;
        }
        finally { Cursor = Cursors.Default; }

        _content.SuspendLayout();
        foreach (Control c in _content.Controls.Cast<Control>().ToList()) { _content.Controls.Remove(c); c.Dispose(); }
        _content.Controls.Add(view);
        _content.ResumeLayout();

        if (_current != null && _buttons.TryGetValue(_current, out var old)) old.Active = false;
        _buttons[key].Active = true;
        _current = key;
    }

    void ToggleTheme()
    {
        if (!ConfirmLeave()) return;
        AppSettings.SaveTheme(Session.UserId, !Theme.Dark);
        _closingConfirmed = true;
        RestartRequested = true;
        Close();
    }

    void Logout()
    {
        if (!Ui.Confirm("¿Desea cerrar la sesión?")) return;
        if (!ConfirmLeave()) return;
        _closingConfirmed = true;
        LogoutRequested = true;
        Close();
    }

    void OnClosingCheck(object sender, FormClosingEventArgs e)
    {
        if (_closingConfirmed || e.CloseReason != CloseReason.UserClosing) return;
        if (!ConfirmLeave()) { e.Cancel = true; return; }
        if (CashService.CurrentId(Session.UserId) != null && Session.Can("caja") &&
            !Ui.Confirm("Su caja sigue abierta. Puede cerrarla luego desde el módulo Caja.\n¿Desea salir del sistema?"))
            e.Cancel = true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F2 && Session.Can("ventas"))
        {
            if (_current != "ventas") Navigate("ventas");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
