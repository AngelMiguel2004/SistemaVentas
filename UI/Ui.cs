using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SistemaVentas;

/// <summary>Paleta de colores. Se cambia con Apply() (claro / oscuro) antes de construir las ventanas.</summary>
public static class Theme
{
    public static bool Dark { get; private set; }

    public static Color Background { get; private set; }
    public static Color Surface { get; private set; }
    public static Color SurfaceAlt { get; private set; }
    public static Color Text { get; private set; }
    public static Color Muted { get; private set; }
    public static Color Border { get; private set; }
    public static Color Input { get; private set; }
    public static Color Selection { get; private set; }
    public static Color EditableCell { get; private set; }
    public static Color RowDanger { get; private set; }
    public static Color RowWarning { get; private set; }

    // Fondos de botones (texto blanco encima)
    public static Color Primary { get; private set; }
    public static Color Success { get; private set; }
    public static Color Danger { get; private set; }
    public static Color Warning { get; private set; }
    public static Color Neutral { get; private set; }
    public static Color Purple { get; private set; }

    // Colores para texto sobre la superficie
    public static Color PrimaryText { get; private set; }
    public static Color SuccessText { get; private set; }
    public static Color DangerText { get; private set; }
    public static Color WarningText { get; private set; }

    public static Color Sidebar { get; private set; }
    public static Color SidebarHover { get; private set; }
    public static Color SidebarActive { get; private set; }
    public static Color SidebarText { get; private set; }
    public static Color SidebarMuted { get; private set; }

    static Theme() => Apply(false);

    public static void Apply(bool dark)
    {
        Dark = dark;
        Primary = Color.FromArgb(37, 99, 235);
        Success = Color.FromArgb(22, 163, 74);
        Danger = Color.FromArgb(220, 38, 38);
        Warning = Color.FromArgb(217, 119, 6);
        Purple = Color.FromArgb(124, 58, 237);
        SidebarText = Color.FromArgb(203, 213, 225);
        SidebarMuted = Color.FromArgb(100, 116, 139);
        SidebarActive = Color.FromArgb(30, 58, 138);

        if (!dark)
        {
            Background = Color.FromArgb(241, 245, 249);
            Surface = Color.White;
            SurfaceAlt = Color.FromArgb(248, 250, 252);
            Text = Color.FromArgb(15, 23, 42);
            Muted = Color.FromArgb(100, 116, 139);
            Border = Color.FromArgb(226, 232, 240);
            Input = Color.White;
            Selection = Color.FromArgb(219, 234, 254);
            EditableCell = Color.FromArgb(239, 246, 255);
            RowDanger = Color.FromArgb(254, 226, 226);
            RowWarning = Color.FromArgb(254, 243, 199);
            Neutral = Color.FromArgb(100, 116, 139);
            PrimaryText = Color.FromArgb(37, 99, 235);
            SuccessText = Color.FromArgb(21, 128, 61);
            DangerText = Color.FromArgb(220, 38, 38);
            WarningText = Color.FromArgb(180, 83, 9);
            Sidebar = Color.FromArgb(15, 23, 42);
            SidebarHover = Color.FromArgb(30, 41, 59);
        }
        else
        {
            Background = Color.FromArgb(11, 17, 32);
            Surface = Color.FromArgb(17, 24, 39);
            SurfaceAlt = Color.FromArgb(24, 33, 52);
            Text = Color.FromArgb(226, 232, 240);
            Muted = Color.FromArgb(148, 163, 184);
            Border = Color.FromArgb(39, 51, 72);
            Input = Color.FromArgb(11, 17, 32);
            Selection = Color.FromArgb(30, 58, 95);
            EditableCell = Color.FromArgb(22, 36, 62);
            RowDanger = Color.FromArgb(69, 26, 30);
            RowWarning = Color.FromArgb(62, 48, 14);
            Neutral = Color.FromArgb(71, 85, 105);
            PrimaryText = Color.FromArgb(96, 165, 250);
            SuccessText = Color.FromArgb(74, 222, 128);
            DangerText = Color.FromArgb(248, 113, 113);
            WarningText = Color.FromArgb(251, 191, 36);
            Sidebar = Color.FromArgb(3, 7, 18);
            SidebarHover = Color.FromArgb(17, 24, 39);
        }

#pragma warning disable WFO5001
        try { Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic); } catch { }
#pragma warning restore WFO5001
    }
}


public enum MsgKind { Info, Success, Warning, Error, Question }

public static class Ui
{
    public const string AppName = "Sistema de Ventas";
    public const string IconFont = "Segoe MDL2 Assets";

    public static Font F(float size = 10f, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static void StyleForm(Form f)
    {
        f.BackColor = Theme.Background;
        f.ForeColor = Theme.Text;
        f.Font = F();
    }

    public static Button Btn(string text, Color? back = null, int width = 130, int height = 34)
    {
        var bg = back ?? Theme.Primary;
        var b = new Button
        {
            Text = text, Width = width, Height = height, FlatStyle = FlatStyle.Flat,
            BackColor = bg, ForeColor = Color.White, Font = F(9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand, Margin = new Padding(0, 4, 8, 4), UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(bg, 0.15f);
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(bg, 0.05f);
        return b;
    }

    /// <summary>Botón secundario (contorno), para acciones menos importantes.</summary>
    public static Button GhostBtn(string text, int width = 130, int height = 34)
    {
        var b = new Button
        {
            Text = text, Width = width, Height = height, FlatStyle = FlatStyle.Flat, BackColor = Theme.Surface,
            ForeColor = Theme.Text, Font = F(9.5f, FontStyle.Bold), Cursor = Cursors.Hand,
            Margin = new Padding(0, 4, 8, 4), UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderColor = Theme.Border;
        b.FlatAppearance.MouseOverBackColor = Theme.SurfaceAlt;
        return b;
    }

    public static Label Lbl(string text, float size = 10f, bool bold = false, Color? color = null) => new()
    {
        Text = text, AutoSize = true, Font = F(size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color ?? Theme.Text, Margin = new Padding(0, 11, 6, 0), BackColor = Color.Transparent,
    };

    public static TextBox Txt(int width = 200) => new()
    {
        Width = width, Font = F(10.5f), Margin = new Padding(0, 6, 12, 4),
        BackColor = Theme.Input, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
    };

    public static CheckBox Check(string text) => new()
    {
        Text = text, AutoSize = true, Font = F(10), ForeColor = Theme.Text, Margin = new Padding(0, 10, 16, 0),
    };

    public static NumericUpDown Num(int decimals, decimal max = 999_999_999m, int width = 100, decimal min = 0) => new()
    {
        DecimalPlaces = decimals, Maximum = max, Minimum = min, Width = width, Font = F(10.5f),
        ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 6, 12, 4),
        BackColor = Theme.Input, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
    };

    public static ComboBox Combo(int width = 220, bool editable = false) => new()
    {
        Width = width, Font = F(10.5f), Margin = new Padding(0, 6, 12, 4),
        DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
        AutoCompleteMode = editable ? AutoCompleteMode.SuggestAppend : AutoCompleteMode.None,
        AutoCompleteSource = editable ? AutoCompleteSource.ListItems : AutoCompleteSource.None,
        FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Text,
    };

    public static DateTimePicker Date(DateTime value) => new()
    {
        Value = value, Format = DateTimePickerFormat.Short, Width = 120, Font = F(10.5f), Margin = new Padding(0, 6, 12, 4),
        CalendarMonthBackground = Theme.Input, CalendarForeColor = Theme.Text,
    };

    public static void BindCombo(ComboBox cbo, DataTable dt, string display = "nombre", string value = "id")
    {
        cbo.DisplayMember = display;
        cbo.ValueMember = value;
        cbo.DataSource = dt;
    }

    public static FlowLayoutPanel Toolbar() => new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true, Padding = new Padding(0, 0, 0, 8), BackColor = Color.Transparent,
    };

    public static Panel Surface(Control inner, int padding = 12)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(padding) };
        inner.Dock = DockStyle.Fill;
        p.Controls.Add(inner);
        return p;
    }

    public static DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Theme.Surface,
            BorderStyle = BorderStyle.None, RowHeadersVisible = false, EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 38, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Theme.Border,
            Font = F(9.75f), ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
        };
        g.ColumnHeadersDefaultCellStyle.BackColor = Theme.SurfaceAlt;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        g.ColumnHeadersDefaultCellStyle.Font = F(9.25f, FontStyle.Bold);
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.SurfaceAlt;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        g.DefaultCellStyle.BackColor = Theme.Surface;
        g.DefaultCellStyle.ForeColor = Theme.Text;
        g.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        g.DefaultCellStyle.SelectionForeColor = Theme.Text;
        g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        g.RowTemplate.Height = 32;

        // Mensaje cuando no hay registros
        g.Paint += (_, e) =>
        {
            if (g.Rows.Count > 0 || g.Columns.Count == 0) return;
            var area = new Rectangle(0, g.ColumnHeadersHeight, g.Width, g.Height - g.ColumnHeadersHeight);
            TextRenderer.DrawText(e.Graphics, "No hay datos para mostrar", F(10), area, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        return g;
    }

    /// <summary>Enlaza un DataTable a la grilla. Oculta "id" y columnas que empiezan con "_".</summary>
    public static void Bind(DataGridView g, DataTable dt)
    {
        g.DataSource = dt;
        foreach (DataGridViewColumn c in g.Columns)
        {
            if (c.Name == "id" || c.Name.StartsWith("_")) c.Visible = false;
            if (c.ValueType == typeof(double))
            {
                c.DefaultCellStyle.Format = "N2";
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            else if (c.ValueType == typeof(long))
            {
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        }
        g.Invalidate();
    }

    public static DataRow SelectedRow(DataGridView g)
        => g.CurrentRow?.DataBoundItem is DataRowView v ? v.Row : null;

    public static long? SelectedId(DataGridView g)
    {
        var r = SelectedRow(g);
        return r == null ? null : Convert.ToInt64(r["id"]);
    }

    // ---------- Mensajes (ventanas propias con el tema de la aplicación) ----------
    public static void Info(string msg) => MessageDialog.Show(msg, MsgKind.Info);
    public static void Warn(string msg) => MessageDialog.Show(msg, MsgKind.Warning);
    public static void Error(string msg) => MessageDialog.Show(msg, MsgKind.Error);
    public static void Success(string msg) => MessageDialog.Show(msg, MsgKind.Success);
    public static bool Confirm(string msg) => MessageDialog.Show(msg, MsgKind.Question) == DialogResult.Yes;

    /// <summary>Notificación breve en la esquina inferior derecha que desaparece sola.</summary>
    public static void Toast(string msg, MsgKind kind = MsgKind.Success) => ToastForm.ShowToast(msg, kind);

    public static void OpenFile(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Error("No se pudo abrir el archivo:\n" + ex.Message); }
    }

    /// <summary>Cuadro de diálogo simple para pedir un texto.</summary>
    public static string Prompt(string title, string label, string value = "")
    {
        using var f = new DialogForm(title, 440);
        var txt = Txt(380);
        txt.Text = value;
        var l = Lbl(label);
        f.Body.Controls.Add(l);
        f.Body.SetFlowBreak(l, true);
        f.Body.Controls.Add(txt);
        f.BtnOk.Text = "Aceptar";
        f.FinishLayout(80);
        return f.ShowDialog() == DialogResult.OK ? txt.Text.Trim() : null;
    }

    /// <summary>Pide un monto (fondo de caja, retiro, etc.).</summary>
    public static decimal? PromptAmount(string title, string label, decimal value = 0)
    {
        using var f = new DialogForm(title, 400);
        var num = Num(2, width: 200);
        num.Value = value;
        num.Font = F(14, FontStyle.Bold);
        var l = Lbl(label);
        f.Body.Controls.Add(l);
        f.Body.SetFlowBreak(l, true);
        f.Body.Controls.Add(num);
        f.BtnOk.Text = "Aceptar";
        f.FinishLayout(90);
        f.Shown += (_, _) => { num.Select(0, num.Text.Length); num.Focus(); };
        return f.ShowDialog() == DialogResult.OK ? num.Value : null;
    }

    /// <summary>Muestra una tabla en una ventana (ej. detalle de una venta).</summary>
    public static void ShowTable(string title, string subtitle, DataTable dt, int width = 840, int height = 500)
    {
        using var f = new Form
        {
            Text = title, Width = width, Height = height, StartPosition = FormStartPosition.CenterParent,
            Padding = new Padding(16), MinimizeBox = false, ShowInTaskbar = false,
        };
        StyleForm(f);
        var grid = Grid();
        var lbl = Lbl(subtitle, 10, true);
        lbl.Dock = DockStyle.Top;
        lbl.Padding = new Padding(0, 0, 0, 10);
        var surface = Surface(grid, 6);
        f.Controls.Add(surface);
        f.Controls.Add(lbl);
        surface.BringToFront();
        f.Load += (_, _) => Bind(grid, dt);
        f.ShowDialog();
    }

    public static string Csv(DataTable dt)
    {
        var sep = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
        var cols = dt.Columns.Cast<DataColumn>().Where(c => c.ColumnName != "id" && !c.ColumnName.StartsWith("_")).ToList();
        string Q(object v)
        {
            var s = v is double d ? d.ToString("0.00", CultureInfo.CurrentCulture) : Convert.ToString(v, CultureInfo.CurrentCulture) ?? "";
            return s.Contains(sep) || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(sep, cols.Select(c => Q(c.ColumnName))));
        foreach (DataRow r in dt.Rows)
            sb.AppendLine(string.Join(sep, cols.Select(c => Q(r[c]))));
        return sb.ToString();
    }

    /// <summary>Guarda una tabla como CSV (se abre en Excel) preguntando la ubicación.</summary>
    public static void ExportCsv(DataTable dt, string baseName)
    {
        if (dt == null || dt.Rows.Count == 0) { Warn("No hay datos para exportar."); return; }
        using var dlg = new SaveFileDialog
        {
            Filter = "CSV para Excel (*.csv)|*.csv",
            FileName = $"{baseName}_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            InitialDirectory = AppPaths.Reportes,
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, Csv(dt), new System.Text.UTF8Encoding(true));
        Audit.Log("Exportación", Path.GetFileName(dlg.FileName));
        if (Confirm("Archivo exportado. ¿Desea abrirlo?")) OpenFile(dlg.FileName);
    }
}

/// <summary>Ventana de mensaje con el estilo de la aplicación (reemplaza a MessageBox).</summary>
public class MessageDialog : Form
{
    MessageDialog(string message, MsgKind kind)
    {
        Text = Ui.AppName;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        Ui.StyleForm(this);
        BackColor = Theme.Surface;

        var (title, color, glyph) = kind switch
        {
            MsgKind.Success => ("Listo", Theme.Success, "✓"),
            MsgKind.Warning => ("Atención", Theme.Warning, "!"),
            MsgKind.Error => ("Error", Theme.Danger, "✕"),
            MsgKind.Question => ("Confirmar", Theme.Primary, "?"),
            _ => ("Información", Theme.Primary, "i"),
        };

        var icon = new CircleIcon(glyph, color) { Location = new Point(24, 24), Size = new Size(44, 44) };
        var t = new Label { Text = title, AutoSize = true, Font = Ui.F(12.5f, FontStyle.Bold), ForeColor = Theme.Text, Location = new Point(84, 22) };
        var m = new Label
        {
            Text = message, AutoSize = true, MaximumSize = new Size(370, 0), Font = Ui.F(10),
            ForeColor = Theme.Text, Location = new Point(84, 52),
        };
        Controls.AddRange(new Control[] { icon, t, m });

        var bar = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.SurfaceAlt };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(0, 10, 14, 0) };
        bar.Controls.Add(flow);
        if (kind == MsgKind.Question)
        {
            var yes = Ui.Btn("Sí", Theme.Primary, 100);
            var no = Ui.GhostBtn("No", 100);
            yes.DialogResult = DialogResult.Yes;
            no.DialogResult = DialogResult.No;
            flow.Controls.Add(yes);
            flow.Controls.Add(no);
            AcceptButton = yes;
            CancelButton = no;
        }
        else
        {
            var ok = Ui.Btn("Aceptar", color == Theme.Warning ? Theme.Primary : color, 110);
            ok.DialogResult = DialogResult.OK;
            flow.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
        }
        Controls.Add(bar);

        var textHeight = TextRenderer.MeasureText(message, m.Font, new Size(370, 0), TextFormatFlags.WordBreak).Height;
        ClientSize = new Size(490, Math.Max(92, 60 + textHeight) + 24 + bar.Height);
    }

    public static DialogResult Show(string message, MsgKind kind)
    {
        var owner = Form.ActiveForm;
        if (owner is ToastForm) owner = owner.Owner;
        using var d = new MessageDialog(message, kind)
        {
            StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
            TopMost = owner == null,
        };
        if (kind == MsgKind.Error) System.Media.SystemSounds.Hand.Play();
        else if (kind == MsgKind.Warning) System.Media.SystemSounds.Exclamation.Play();
        return owner != null ? d.ShowDialog(owner) : d.ShowDialog();
    }
}

/// <summary>Círculo de color con un símbolo (íconos de mensajes y avatar del usuario).</summary>
public class CircleIcon : Control
{
    readonly string _glyph;
    readonly Color _color;

    public CircleIcon(string glyph, Color color)
    {
        _glyph = glyph;
        _color = color;
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var b = new SolidBrush(_color);
        e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        using var f = Ui.F(Height * 0.36f, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, _glyph, f, new Rectangle(0, 0, Width, Height), Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Notificación que aparece y se desvanece sola.</summary>
public class ToastForm : Form
{
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 2600 };
    protected override bool ShowWithoutActivation => true;

    ToastForm(string msg, MsgKind kind)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Dark ? Theme.SurfaceAlt : Color.FromArgb(30, 41, 59);
        Size = new Size(360, 62);
        var color = kind switch { MsgKind.Error => Theme.Danger, MsgKind.Warning => Theme.Warning, MsgKind.Info => Theme.Primary, _ => Theme.Success };
        var strip = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = color };
        var icon = new CircleIcon(kind == MsgKind.Success ? "✓" : kind == MsgKind.Error ? "✕" : "!", color) { Location = new Point(20, 17), Size = new Size(28, 28) };
        var l = new Label
        {
            Text = msg, AutoSize = false, Location = new Point(60, 0), Size = new Size(290, 62), Font = Ui.F(10),
            ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        };
        Controls.AddRange(new Control[] { strip, icon, l });
        _timer.Tick += (_, _) =>
        {
            Opacity -= 0.12;
            _timer.Interval = 30;
            if (Opacity <= 0.05) { _timer.Stop(); Close(); }
        };
        Click += (_, _) => Close();
        l.Click += (_, _) => Close();
    }

    public static void ShowToast(string msg, MsgKind kind)
    {
        var owner = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Visible && f is not ToastForm);
        var t = new ToastForm(msg, kind);
        var area = owner != null ? owner.Bounds : Screen.PrimaryScreen.WorkingArea;
        t.Location = new Point(area.Right - t.Width - 28, area.Bottom - t.Height - 46);
        t.FormClosed += (_, _) => { t._timer.Dispose(); t.Dispose(); };
        if (owner != null) t.Show(owner); else t.Show();
        t._timer.Start();
    }
}

/// <summary>Formulario modal base con botones Guardar/Cancelar.</summary>
public class DialogForm : Form
{
    public FlowLayoutPanel Body { get; }
    public Button BtnOk { get; }
    public Button BtnCancel { get; }

    public DialogForm(string title, int width)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Ui.StyleForm(this);
        BackColor = Theme.Surface;
        Width = width;

        var titleLbl = new Label { Text = title, Dock = DockStyle.Top, Height = 44, Font = Ui.F(13, FontStyle.Bold), ForeColor = Theme.Text, Padding = new Padding(20, 12, 0, 0) };
        Body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoScroll = true, Padding = new Padding(20, 4, 20, 8) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.SurfaceAlt, Padding = new Padding(0, 10, 12, 0) };
        BtnOk = Ui.Btn("Guardar", Theme.Primary, 120);
        BtnCancel = Ui.GhostBtn("Cancelar", 110);
        BtnOk.Click += (_, _) => { if (OnAccept()) DialogResult = DialogResult.OK; };
        BtnCancel.DialogResult = DialogResult.Cancel;
        buttons.Controls.Add(BtnOk);
        buttons.Controls.Add(BtnCancel);
        Controls.Add(Body);
        Controls.Add(buttons);
        Controls.Add(titleLbl);
        Body.BringToFront();
        AcceptButton = BtnOk;
        CancelButton = BtnCancel;
    }

    public void FinishLayout(int bodyHeight) => ClientSize = new Size(ClientSize.Width, bodyHeight + 44 + 58 + 16);

    /// <summary>Validar y guardar. Devolver true para cerrar el diálogo.</summary>
    protected virtual bool OnAccept() => true;
}

/// <summary>Contenedor estándar de cada pantalla: título, subtítulo, acciones y cuerpo.</summary>
public class ViewBase : UserControl
{
    protected Panel Body { get; }
    readonly FlowLayoutPanel _actions;

    public ViewBase(string title, string subtitle)
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Padding = new Padding(24, 16, 24, 16);
        Font = Ui.F();
        DoubleBuffered = true;

        var header = new Panel { Dock = DockStyle.Top, Height = 64 };
        var t = Ui.Lbl(title, 17, true);
        t.Location = new Point(0, 0);
        var s = Ui.Lbl(subtitle, 9.5f, false, Theme.Muted);
        s.Location = new Point(2, 36);
        _actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        header.Controls.Add(t);
        header.Controls.Add(s);
        header.Controls.Add(_actions);

        Body = new Panel { Dock = DockStyle.Fill };
        Controls.Add(Body);
        Controls.Add(header);
        Body.BringToFront();
    }

    /// <summary>Botón en la esquina superior derecha de la pantalla.</summary>
    protected Button HeaderButton(string text, Color color, Action onClick, int width = 130)
    {
        var b = Ui.Btn(text, color, width);
        b.Click += (_, _) => onClick();
        _actions.Controls.Add(b);
        return b;
    }

    protected Button HeaderGhostButton(string text, Action onClick, int width = 130)
    {
        var b = Ui.GhostBtn(text, width);
        b.Click += (_, _) => onClick();
        _actions.Controls.Add(b);
        return b;
    }
}

/// <summary>Pestañas planas que respetan el tema (reemplazo de TabControl).</summary>
public class TabStrip : Panel
{
    readonly FlowLayoutPanel _bar = new() { Dock = DockStyle.Top, Height = 42, WrapContents = false, Padding = new Padding(0) };
    readonly Panel _host = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
    readonly List<(Button Tab, Panel Underline, Control Page)> _tabs = new();

    public event Action<int> SelectedChanged;
    public int SelectedIndex { get; private set; } = -1;

    public TabStrip()
    {
        Dock = DockStyle.Fill;
        var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border };
        Controls.Add(_host);
        Controls.Add(line);
        Controls.Add(_bar);
        _host.BringToFront();
    }

    public void Add(string title, Control page)
    {
        int index = _tabs.Count;
        var holder = new Panel { Width = TextRenderer.MeasureText(title, Ui.F(10, FontStyle.Bold)).Width + 36, Height = 42, Margin = new Padding(0, 0, 4, 0) };
        var tab = new Button
        {
            Text = title, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Font = Ui.F(10, FontStyle.Bold),
            BackColor = Theme.Background, ForeColor = Theme.Muted, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
        };
        tab.FlatAppearance.BorderSize = 0;
        tab.FlatAppearance.MouseOverBackColor = Theme.SurfaceAlt;
        var underline = new Panel { Dock = DockStyle.Bottom, Height = 3, BackColor = Theme.Background };
        holder.Controls.Add(tab);
        holder.Controls.Add(underline);
        tab.Click += (_, _) => Select(index);
        _bar.Controls.Add(holder);

        page.Dock = DockStyle.Fill;
        page.Visible = false;
        _host.Controls.Add(page);
        _tabs.Add((tab, underline, page));
        if (index == 0) Select(0);
    }

    public void Select(int index)
    {
        for (int i = 0; i < _tabs.Count; i++)
        {
            var (tab, underline, page) = _tabs[i];
            bool active = i == index;
            page.Visible = active;
            tab.ForeColor = active ? Theme.PrimaryText : Theme.Muted;
            underline.BackColor = active ? Theme.Primary : Theme.Background;
        }
        SelectedIndex = index;
        SelectedChanged?.Invoke(index);
    }
}

/// <summary>Botón del menú lateral con ícono.</summary>
public class NavButton : Control
{
    readonly string _glyph;
    bool _hover, _active;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Active { get => _active; set { _active = value; Invalidate(); } }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color? TextColor { get; set; }

    public NavButton(string text, string glyph, int height = 36)
    {
        Text = text;
        _glyph = glyph;
        Height = height;
        Width = 220;
        Margin = new Padding(0);
        Cursor = Cursors.Hand;
        Font = Ui.F(9.75f);
        DoubleBuffered = true;
        SetStyle(ControlStyles.Selectable, false);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Active ? Theme.SidebarActive : _hover ? Theme.SidebarHover : Theme.Sidebar);
        if (Active)
            using (var b = new SolidBrush(Color.FromArgb(96, 165, 250))) g.FillRectangle(b, 0, 6, 3, Height - 12);
        var fore = Active ? Color.White : TextColor ?? Theme.SidebarText;
        using var iconFont = new Font(Ui.IconFont, 11.5f);
        TextRenderer.DrawText(g, _glyph, iconFont, new Rectangle(14, 0, 30, Height), fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using var textFont = Ui.F(9.75f, Active ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, Text, textFont, new Rectangle(52, 0, Width - 56, Height), fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Gráfico de barras sencillo dibujado con GDI+.</summary>
public class BarChart : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<(string Label, decimal Value)> Data { get; set; } = new();

    public BarChart()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Surface;
        Font = Ui.F(9);
    }

    static string Compact(decimal v) =>
        v >= 1_000_000 ? (v / 1_000_000m).ToString("0.#") + "M" :
        v >= 1_000 ? (v / 1_000m).ToString("0.#") + "K" : v.ToString("0");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var titleFont = Ui.F(11, FontStyle.Bold);
        using var textBrush = new SolidBrush(Theme.Text);
        using var mutedBrush = new SolidBrush(Theme.Muted);
        using var barBrush = new SolidBrush(Theme.Primary);
        using var gridPen = new Pen(Theme.Border);
        g.DrawString(Title, titleFont, textBrush, 14, 12);

        var area = new Rectangle(20, 60, Width - 40, Height - 98);
        if (area.Width <= 0 || area.Height <= 0 || Data.Count == 0) return;
        for (int i = 0; i <= 3; i++)
        {
            int y = area.Bottom - i * area.Height / 4;
            g.DrawLine(gridPen, area.Left, y, area.Right, y);
        }

        decimal max = Math.Max(Data.Max(d => d.Value), 1);
        float slot = area.Width / (float)Data.Count;
        float bw = Math.Min(slot * 0.55f, 56);
        var center = new StringFormat { Alignment = StringAlignment.Center };

        for (int i = 0; i < Data.Count; i++)
        {
            var (label, value) = Data[i];
            float h = (float)(value / max) * (area.Height - 18);
            float x = area.Left + i * slot + (slot - bw) / 2;
            float y = area.Bottom - h;
            if (h > 0)
            {
                using var path = RoundedTop(new RectangleF(x, y, bw, h), Math.Min(6, h / 2));
                g.FillPath(barBrush, path);
            }
            g.DrawString(Compact(value), Font, textBrush, new RectangleF(x - 20, y - 18, bw + 40, 16), center);
            g.DrawString(label, Font, mutedBrush, new RectangleF(area.Left + i * slot, area.Bottom + 6, slot, 18), center);
        }
    }

    static GraphicsPath RoundedTop(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        if (rad < 1) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddLine(r.Right, r.Top + rad, r.Right, r.Bottom);
        p.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
        p.CloseFigure();
        return p;
    }
}
