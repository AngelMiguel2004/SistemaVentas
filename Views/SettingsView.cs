namespace SistemaVentas;

public class SettingsView : ViewBase
{
    readonly Dictionary<string, TextBox> _fields = new();
    readonly NumericUpDown _itbis = Ui.Num(2, 100, 120);
    readonly ComboBox _formato = Ui.Combo(220);
    readonly CheckBox _usarNcf = Ui.Check("Emitir comprobantes fiscales (NCF) en las ventas");
    readonly CheckBox _requerirCaja = Ui.Check("Exigir caja abierta para cobrar");
    readonly CheckBox _autoBackup = Ui.Check("Crear un respaldo automático cada día al iniciar");
    readonly NumericUpDown _conservar = Ui.Num(0, 365, 90, 1);
    readonly DataGridView _ncf = Ui.Grid();
    readonly PictureBox _logo = new() { Size = new Size(160, 100), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
    DataTable _ncfData;

    static readonly (string Key, string Label)[] Empresa =
    {
        ("empresa_nombre", "Nombre de la empresa"),
        ("empresa_rnc", "RNC"),
        ("empresa_direccion", "Dirección"),
        ("empresa_telefono", "Teléfono"),
        ("empresa_email", "Correo electrónico"),
        ("mensaje_factura", "Mensaje al pie de la factura"),
    };

    static readonly (string Key, string Label)[] Facturacion =
    {
        ("moneda", "Símbolo de moneda"),
        ("prefijo_factura", "Prefijo del número interno de factura"),
    };

    public SettingsView() : base("Configuración", "Empresa, facturación, comprobantes fiscales y respaldos")
    {
        HeaderButton("Guardar cambios", Theme.Success, Save, 150);

        var tabs = new TabStrip();
        tabs.Add("Empresa", BuildEmpresa());
        tabs.Add("Facturación", BuildFacturacion());
        tabs.Add("Comprobantes NCF", BuildNcf());
        tabs.Add("Respaldos", BuildRespaldo());
        Body.Controls.Add(tabs);

        Load += (_, _) => LoadValues();
    }

    static (Panel Page, TableLayoutPanel Table) Page()
    {
        var page = new Panel { BackColor = Theme.Surface, Padding = new Padding(24, 16, 24, 16), AutoScroll = true };
        var tl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        tl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        tl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        page.Controls.Add(tl);
        return (page, tl);
    }

    static void Row(TableLayoutPanel tl, string label, Control c)
    {
        var l = Ui.Lbl(label, 10, true);
        l.Margin = new Padding(0, 12, 0, 0);
        tl.Controls.Add(l);
        tl.Controls.Add(c);
    }

    static void Span(TableLayoutPanel tl, Control c)
    {
        tl.Controls.Add(c);
        tl.SetColumnSpan(c, 2);
    }

    Panel BuildEmpresa()
    {
        var (page, tl) = Page();
        foreach (var (key, label) in Empresa)
        {
            var t = Ui.Txt(480);
            _fields[key] = t;
            Row(tl, label, t);
        }
        var logoBox = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        var elegir = Ui.GhostBtn("Elegir imagen…", 140);
        elegir.Click += (_, _) => ChooseLogo();
        var quitar = Ui.GhostBtn("Quitar", 90);
        quitar.Click += (_, _) =>
        {
            if (!File.Exists(AppPaths.Logo) || !Ui.Confirm("¿Quitar el logo?")) return;
            _logo.Image?.Dispose(); _logo.Image = null;
            File.Delete(AppPaths.Logo);
            Audit.Log("Configuración", "Logo eliminado");
        };
        logoBox.Controls.AddRange(new Control[] { _logo, elegir, quitar });
        Row(tl, "Logo (factura, reportes e inicio)", logoBox);
        return page;
    }

    Panel BuildFacturacion()
    {
        var (page, tl) = Page();
        foreach (var (key, label) in Facturacion)
        {
            var t = Ui.Txt(220);
            _fields[key] = t;
            Row(tl, label, t);
        }
        Row(tl, "Tasa de ITBIS (%)", _itbis);
        _formato.Items.AddRange(new object[] { "Carta", "Ticket 80 mm" });
        Row(tl, "Formato de factura", _formato);
        Span(tl, _requerirCaja);
        var info = Ui.Lbl("Los precios se registran SIN ITBIS. El impuesto se calcula sobre la base después de descuentos,\n" +
                          "solo para productos gravados. El formato \"Ticket 80 mm\" es para impresoras térmicas.", 9, false, Theme.Muted);
        info.Margin = new Padding(0, 16, 0, 0);
        Span(tl, info);
        return page;
    }

    Panel BuildNcf()
    {
        var page = new Panel { BackColor = Theme.Surface, Padding = new Padding(20, 12, 20, 12) };
        var top = Ui.Toolbar();
        top.Controls.Add(_usarNcf);
        var info = Ui.Lbl("Registre los rangos autorizados por la DGII. \"Siguiente\" es el próximo número que se emitirá. " +
                          "B01, B14 y B15 exigen cliente con RNC o cédula.", 9, false, Theme.Muted);
        info.MaximumSize = new Size(900, 0);
        top.Controls.Add(info);
        top.SetFlowBreak(_usarNcf, true);
        _ncf.ReadOnly = false;
        _ncf.DataError += (_, e) => { e.ThrowException = false; Ui.Warn("Valor no válido en la tabla de comprobantes."); };
        page.Controls.Add(_ncf);
        page.Controls.Add(top);
        _ncf.BringToFront();
        return page;
    }

    Panel BuildRespaldo()
    {
        var (page, tl) = Page();
        Span(tl, _autoBackup);
        Row(tl, "Respaldos automáticos a conservar", _conservar);
        var ultimo = Ui.Lbl($"Último respaldo automático: {AppSettings.Get("ultimo_respaldo", "nunca")}", 9.5f, false, Theme.Muted);
        Span(tl, ultimo);
        var tools = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 16, 0, 0) };
        var backup = Ui.Btn("Respaldar ahora…", Theme.Primary, 170);
        backup.Click += (_, _) => Backup();
        var carpeta = Ui.GhostBtn("Abrir carpeta de respaldos", 210);
        carpeta.Click += (_, _) => Ui.OpenFile(AppPaths.Respaldos);
        var facturas = Ui.GhostBtn("Abrir carpeta de facturas", 200);
        facturas.Click += (_, _) => Ui.OpenFile(AppPaths.Facturas);
        tools.Controls.AddRange(new Control[] { backup, carpeta, facturas });
        Span(tl, tools);
        var db = Ui.Lbl($"Base de datos: {Db.DbPath}", 9, false, Theme.Muted);
        Span(tl, db);
        var tip = Ui.Lbl("Recomendación: copie periódicamente la carpeta de respaldos a una memoria USB o a la nube.", 9, false, Theme.WarningText);
        Span(tl, tip);
        return page;
    }

    void LoadValues()
    {
        foreach (var (key, t) in _fields) t.Text = AppSettings.Get(key);
        _itbis.Value = AppSettings.ItbisPct;
        _formato.SelectedItem = AppSettings.Get("formato_factura", "Carta");
        if (_formato.SelectedIndex < 0) _formato.SelectedIndex = 0;
        _usarNcf.Checked = AppSettings.Flag("usar_ncf", true);
        _requerirCaja.Checked = AppSettings.Flag("requerir_caja", true);
        _autoBackup.Checked = AppSettings.Flag("respaldo_automatico", true);
        _conservar.Value = int.TryParse(AppSettings.Get("respaldos_conservar", "15"), out var k) ? Math.Clamp(k, 1, 365) : 15;
        if (File.Exists(AppPaths.Logo))
            using (var img = Image.FromFile(AppPaths.Logo)) _logo.Image = new Bitmap(img);

        _ncfData = Db.Query("""
            SELECT tipo AS "Tipo", descripcion AS "Descripción", siguiente AS "Siguiente", hasta AS "Hasta",
                   IFNULL(vencimiento,'') AS "Vence (AAAA-MM-DD)", activo AS "Activo (1/0)",
                   hasta - siguiente + 1 AS "Disponibles"
            FROM ncf_secuencias ORDER BY tipo
            """);
        Ui.Bind(_ncf, _ncfData);
        foreach (DataGridViewColumn c in _ncf.Columns)
        {
            bool editable = c.Name is "Siguiente" or "Hasta" or "Vence (AAAA-MM-DD)" or "Activo (1/0)";
            c.ReadOnly = !editable;
            if (editable) c.DefaultCellStyle.BackColor = Theme.EditableCell;
        }
    }

    void ChooseLogo()
    {
        using var dlg = new OpenFileDialog { Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            using var src = Image.FromFile(dlg.FileName);
            // Se guarda como PNG de máximo 400 px para que la factura no pese demasiado
            double scale = Math.Min(1, 400.0 / Math.Max(src.Width, src.Height));
            using var bmp = new Bitmap(src, Math.Max(1, (int)(src.Width * scale)), Math.Max(1, (int)(src.Height * scale)));
            _logo.Image?.Dispose();
            _logo.Image = null;
            bmp.Save(AppPaths.Logo, System.Drawing.Imaging.ImageFormat.Png);
            _logo.Image = new Bitmap(bmp);
            Audit.Log("Configuración", "Logo actualizado");
            Ui.Toast("Logo actualizado.");
        }
        catch (Exception ex) { Ui.Error("No se pudo cargar la imagen:\n" + ex.Message); }
    }

    void Save()
    {
        if (string.IsNullOrWhiteSpace(_fields["empresa_nombre"].Text)) { Ui.Warn("El nombre de la empresa es obligatorio."); return; }
        _ncf.EndEdit();

        // Validar secuencias NCF antes de guardar nada
        foreach (DataRow r in _ncfData.Rows)
        {
            var tipo = (string)r["Tipo"];
            if (!long.TryParse(Convert.ToString(r["Siguiente"]), out var sig) || !long.TryParse(Convert.ToString(r["Hasta"]), out var hasta) || sig < 1 || hasta < 0)
            { Ui.Warn($"NCF {tipo}: \"Siguiente\" y \"Hasta\" deben ser números positivos."); return; }
            if (sig > 99_999_999 || hasta > 99_999_999) { Ui.Warn($"NCF {tipo}: la secuencia no puede pasar de 8 dígitos."); return; }
            var v = Convert.ToString(r["Vence (AAAA-MM-DD)"]).Trim();
            if (v != "" && !DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            { Ui.Warn($"NCF {tipo}: la fecha de vencimiento debe tener el formato AAAA-MM-DD."); return; }
            if (Convert.ToString(r["Activo (1/0)"]) is not ("0" or "1")) { Ui.Warn($"NCF {tipo}: \"Activo\" debe ser 1 o 0."); return; }
        }

        foreach (var (key, t) in _fields) AppSettings.Set(key, t.Text.Trim());
        AppSettings.Set("itbis_pct", _itbis.Value.ToString(CultureInfo.InvariantCulture));
        AppSettings.Set("formato_factura", (string)_formato.SelectedItem);
        AppSettings.Set("usar_ncf", _usarNcf.Checked ? "1" : "0");
        AppSettings.Set("requerir_caja", _requerirCaja.Checked ? "1" : "0");
        AppSettings.Set("respaldo_automatico", _autoBackup.Checked ? "1" : "0");
        AppSettings.Set("respaldos_conservar", ((int)_conservar.Value).ToString());
        Db.Tx((c, tx) =>
        {
            foreach (DataRow r in _ncfData.Rows)
                Db.Exec(c, tx, "UPDATE ncf_secuencias SET siguiente=@s, hasta=@h, vencimiento=@v, activo=@a WHERE tipo=@t",
                    "@s", Convert.ToInt64(r["Siguiente"]), "@h", Convert.ToInt64(r["Hasta"]),
                    "@v", Convert.ToString(r["Vence (AAAA-MM-DD)"]).Trim(), "@a", Convert.ToInt64(r["Activo (1/0)"]), "@t", r["Tipo"]);
        });
        Fmt.ResetCache();
        Audit.Log("Configuración", "Configuración del sistema actualizada");
        LoadValues();
        Ui.Toast("Configuración guardada.");
    }

    void Backup()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "Base de datos SQLite (*.db)|*.db",
            FileName = $"ventas_respaldo_{DateTime.Now:yyyyMMdd_HHmm}.db",
            InitialDirectory = AppPaths.Respaldos,
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            Database.Backup(dlg.FileName);
            Audit.Log("Respaldo manual", dlg.FileName);
            Ui.Success("Respaldo creado:\n" + dlg.FileName);
        }
        catch (Exception ex) { Ui.Error("No se pudo crear el respaldo:\n" + ex.Message); }
    }
}
