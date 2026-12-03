namespace SistemaVentas;

public class LoginForm : Form
{
    readonly TextBox _user;
    readonly TextBox _pass;
    readonly Label _error;
    int _intentos;

    public LoginForm()
    {
        Text = "Iniciar sesión · " + Ui.AppName;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(840, 500);
        Ui.StyleForm(this);

        // ----- Panel de marca -----
        var brand = new Panel { Dock = DockStyle.Left, Width = 340, BackColor = Theme.Sidebar };
        var empresa = AppSettings.Get("empresa_nombre", "Mi Empresa");
        int y = 150;
        if (File.Exists(AppPaths.Logo))
        {
            using var img = Image.FromFile(AppPaths.Logo);
            var pic = new PictureBox { Image = new Bitmap(img), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(96, 72), Location = new Point(36, 60), BackColor = Color.Transparent };
            brand.Controls.Add(pic);
            y = 160;
        }
        var b1 = Ui.Lbl("Sistema de Ventas", 22, true, Color.White); b1.Location = new Point(34, y);
        var b2 = Ui.Lbl("Facturación · Inventario · Caja · Reportes", 10, false, Theme.SidebarText); b2.Location = new Point(38, y + 48);
        var b3 = Ui.Lbl(empresa, 10, true, Color.FromArgb(147, 197, 253)); b3.Location = new Point(38, 430);
        var b4 = Ui.Lbl($"Versión {Program.Version}", 8.5f, false, Theme.SidebarMuted); b4.Location = new Point(38, 454);
        brand.Controls.AddRange(new Control[] { b1, b2, b3, b4 });

        // ----- Formulario -----
        var area = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        int x = 60, w = 370;
        var t = Ui.Lbl("Bienvenido", 20, true); t.Location = new Point(x - 2, 70);
        var st = Ui.Lbl("Ingrese sus credenciales para continuar", 10, false, Theme.Muted); st.Location = new Point(x, 112);
        var lu = Ui.Lbl("Usuario", 10, true); lu.Location = new Point(x, 160);
        _user = Ui.Txt(w); _user.Location = new Point(x, 186); _user.Font = Ui.F(12);
        var lp = Ui.Lbl("Contraseña", 10, true); lp.Location = new Point(x, 232);
        _pass = Ui.Txt(w); _pass.Location = new Point(x, 258); _pass.Font = Ui.F(12); _pass.UseSystemPasswordChar = true;
        var show = Ui.Check("Mostrar contraseña"); show.Location = new Point(x, 298); show.ForeColor = Theme.Muted;
        show.CheckedChanged += (_, _) => _pass.UseSystemPasswordChar = !show.Checked;
        _error = Ui.Lbl("", 9.5f, false, Theme.DangerText); _error.Location = new Point(x, 330);
        var btn = Ui.Btn("Ingresar", Theme.Primary, w, 44); btn.Location = new Point(x, 360); btn.Font = Ui.F(11, FontStyle.Bold);
        btn.Click += (_, _) => DoLogin();

        // Alternar tema claro/oscuro
        var theme = new Label
        {
            Text = Theme.Dark ? "" : "", Font = new Font(Ui.IconFont, 13), ForeColor = Theme.Muted,
            AutoSize = true, Location = new Point(440, 18), Cursor = Cursors.Hand,
        };
        new ToolTip().SetToolTip(theme, Theme.Dark ? "Cambiar a tema claro" : "Cambiar a tema oscuro");
        theme.Click += (_, _) =>
        {
            AppSettings.Set("tema", Theme.Dark ? "claro" : "oscuro");
            DialogResult = DialogResult.Retry;
        };

        area.Controls.AddRange(new Control[] { t, st, lu, _user, lp, _pass, show, _error, btn, theme });
        Controls.Add(area);
        Controls.Add(brand);
        AcceptButton = btn;
        Shown += (_, _) => _user.Focus();
    }

    void DoLogin()
    {
        var err = Auth.Login(_user.Text, _pass.Text);
        if (err == null)
        {
            DialogResult = DialogResult.OK;
            return;
        }
        _intentos++;
        _error.Text = err;
        _pass.Clear();
        _pass.Focus();
        if (_intentos >= 5)
        {
            Audit.Log("Bloqueo temporal de acceso", "5 intentos fallidos", _user.Text.Trim());
            Ui.Warn("Demasiados intentos fallidos. Espere 30 segundos.");
            Enabled = false;
            var timer = new System.Windows.Forms.Timer { Interval = 30_000 };
            timer.Tick += (_, _) => { timer.Stop(); timer.Dispose(); Enabled = true; _intentos = 0; _error.Text = ""; };
            timer.Start();
        }
    }
}

public class ChangePasswordDialog : DialogForm
{
    readonly TextBox _actual = Ui.Txt(380), _nueva = Ui.Txt(380), _confirm = Ui.Txt(380);

    public ChangePasswordDialog(bool forced = false) : base(forced ? "Cree su nueva contraseña" : "Cambiar contraseña", 450)
    {
        int h = 0;
        if (forced)
        {
            StartPosition = FormStartPosition.CenterScreen;
            var info = Ui.Lbl($"Hola, {Session.Nombre}. Por seguridad debe reemplazar la contraseña\nasignada por una personal antes de continuar.", 9.5f, false, Theme.Muted);
            info.Margin = new Padding(0, 0, 0, 6);
            Body.Controls.Add(info);
            Body.SetFlowBreak(info, true);
            BtnCancel.Text = "Salir";
            h += 50;
        }
        foreach (var (label, box) in new[] { ("Contraseña actual", _actual), ("Nueva contraseña (6+ caracteres, letras y números)", _nueva), ("Confirmar nueva contraseña", _confirm) })
        {
            box.UseSystemPasswordChar = true;
            var l = Ui.Lbl(label, 9.5f, true);
            l.Margin = new Padding(0, 6, 0, 2);
            Body.Controls.Add(l);
            Body.SetFlowBreak(l, true);
            Body.Controls.Add(box);
            Body.SetFlowBreak(box, true);
            h += 66;
        }
        FinishLayout(h + 10);
    }

    protected override bool OnAccept()
    {
        if (_nueva.Text != _confirm.Text) { Ui.Warn("La confirmación no coincide con la nueva contraseña."); return false; }
        var err = Auth.ChangePassword(Session.UserId, _actual.Text, _nueva.Text);
        if (err != null) { Ui.Warn(err); return false; }
        Ui.Toast("Contraseña actualizada correctamente.");
        return true;
    }
}
