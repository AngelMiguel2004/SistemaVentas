namespace SistemaVentas;

public enum FieldType { Text, Multiline, Decimal, Integer, Check, Lookup, Password }

public class Field
{
    public string Column { get; }
    public string Label { get; }
    public FieldType Type { get; }
    public bool Required { get; init; }
    public string LookupSql { get; init; }     // debe devolver columnas id, nombre
    public object Default { get; init; }
    public bool InsertOnly { get; init; }      // solo se muestra al crear
    public bool Virtual { get; init; }         // no es columna de la tabla (se usa en AfterSave)
    public int MaxLength { get; init; } = 200;

    public Field(string column, string label, FieldType type = FieldType.Text)
    {
        Column = column; Label = label; Type = type;
    }
}

public class CrudConfig
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Entity { get; init; } = "registro";
    public string Table { get; init; } = "";
    /// <summary>Consulta del listado; debe incluir la columna id y usar el parámetro @q (búsqueda).</summary>
    public string ListSql { get; init; } = "";
    public List<Field> Fields { get; init; } = new();
    public string DeleteText { get; init; } = "Eliminar";
    /// <summary>Validación extra: (valores, id o null) → mensaje de error o null.</summary>
    public Func<Dictionary<string, object>, long?, string> Validate { get; init; }
    /// <summary>Verifica si se puede eliminar: id → mensaje de error o null.</summary>
    public Func<long, string> CanDelete { get; init; }
    /// <summary>Se ejecuta dentro de la transacción después de guardar: (conexión, tx, id, esNuevo, valores).</summary>
    public Action<SqliteConnection, SqliteTransaction, long, bool, Dictionary<string, object>> AfterSave { get; init; }
}

/// <summary>Pantalla genérica de listado + alta/edición/baja para catálogos.</summary>
public class CrudView : ViewBase
{
    readonly CrudConfig _cfg;
    readonly DataGridView _grid = Ui.Grid();
    readonly TextBox _search = Ui.Txt(280);
    readonly Label _count = Ui.Lbl("", 9.5f, false, Theme.Muted);

    public CrudView(CrudConfig cfg) : base(cfg.Title, cfg.Subtitle)
    {
        _cfg = cfg;
        HeaderButton("+ Nuevo", Theme.Success, () => Edit(null), 120);
        HeaderGhostButton("Exportar Excel", () => Ui.ExportCsv(_grid.DataSource as DataTable, cfg.Title.Replace(' ', '_')), 140);

        var bar = Ui.Toolbar();
        bar.Controls.Add(Ui.Lbl("Buscar:"));
        _search.PlaceholderText = "Escriba para filtrar…";
        bar.Controls.Add(_search);
        var edit = Ui.GhostBtn("Editar", 100);
        var del = Ui.Btn(cfg.DeleteText, Theme.Danger, 110);
        edit.Click += (_, _) => { var id = Ui.SelectedId(_grid); if (id == null) Ui.Warn("Seleccione un registro."); else Edit(id); };
        del.Click += (_, _) => Delete();
        bar.Controls.Add(edit);
        bar.Controls.Add(del);
        bar.Controls.Add(_count);

        var surface = Ui.Surface(_grid, 4);
        Body.Controls.Add(surface);
        Body.Controls.Add(bar);
        surface.BringToFront();

        _search.TextChanged += (_, _) => LoadData();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Edit(Ui.SelectedId(_grid)); };
        Load += (_, _) => LoadData();
    }

    void LoadData()
    {
        var dt = Db.Query(_cfg.ListSql, "@q", "%" + _search.Text.Trim() + "%");
        Ui.Bind(_grid, dt);
        _count.Text = $"{dt.Rows.Count} registro(s)";
    }

    void Edit(long? id)
    {
        using var dlg = new EditDialog(_cfg, id);
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) LoadData();
    }

    void Delete()
    {
        var id = Ui.SelectedId(_grid);
        if (id == null) { Ui.Warn("Seleccione un registro."); return; }
        var err = _cfg.CanDelete?.Invoke(id.Value);
        if (err != null) { Ui.Warn(err); return; }
        if (!Ui.Confirm($"¿{_cfg.DeleteText} el {_cfg.Entity} seleccionado?")) return;
        var nombre = Convert.ToString(Ui.SelectedRow(_grid)?.ItemArray.Skip(1).FirstOrDefault(v => v is string s && s != ""));
        Db.Exec($"UPDATE {_cfg.Table} SET activo=0 WHERE id=@id", "@id", id.Value);
        Audit.Log($"{_cfg.DeleteText} {_cfg.Entity}", $"#{id} {nombre}");
        LoadData();
        Ui.Toast($"{char.ToUpper(_cfg.Entity[0])}{_cfg.Entity[1..]} {(_cfg.DeleteText == "Desactivar" ? "desactivado" : "eliminado")}.");
    }
}

/// <summary>Formulario de alta/edición construido a partir de la definición de campos.</summary>
public class EditDialog : DialogForm
{
    readonly CrudConfig _cfg;
    readonly long? _id;
    readonly Dictionary<Field, Control> _controls = new();
    public long SavedId { get; private set; }

    public EditDialog(CrudConfig cfg, long? id) : base((id == null ? "Nuevo " : "Editar ") + cfg.Entity, 520)
    {
        _cfg = cfg;
        _id = id;
        int height = 0;

        foreach (var f in cfg.Fields)
        {
            if (f.InsertOnly && id != null) continue;
            Control c = f.Type switch
            {
                FieldType.Multiline => TextInput(f, multiline: true),
                FieldType.Decimal => Ui.Num(2, width: 180),
                FieldType.Integer => Ui.Num(0, width: 180),
                FieldType.Check => Ui.Check(f.Label),
                FieldType.Lookup => Ui.Combo(450),
                FieldType.Password => TextInput(f, password: true),
                _ => TextInput(f),
            };
            c.Margin = new Padding(0, 2, 0, 6);

            if (f.Type != FieldType.Check)
            {
                var label = f.Label + (f.Required && !(f.Type == FieldType.Password && id != null) ? " *" : "");
                var l = Ui.Lbl(label, 9.5f, true);
                l.Margin = new Padding(0, 6, 0, 2);
                Body.Controls.Add(l);
                Body.SetFlowBreak(l, true);
                height += 26;
            }
            if (f.Type == FieldType.Lookup) Ui.BindCombo((ComboBox)c, Db.Query(f.LookupSql));
            Body.Controls.Add(c);
            Body.SetFlowBreak(c, true);
            height += c.Height + 10;
            _controls[f] = c;
        }
        FinishLayout(Math.Min(height + 10, 600));
        Load += (_, _) => FillValues();
    }

    static TextBox TextInput(Field f, bool multiline = false, bool password = false)
    {
        var t = Ui.Txt(450);
        t.MaxLength = f.MaxLength;
        t.UseSystemPasswordChar = password;
        if (multiline) { t.Multiline = true; t.Height = 60; t.ScrollBars = ScrollBars.Vertical; }
        return t;
    }

    void FillValues()
    {
        DataRow row = null;
        if (_id != null)
        {
            var dt = Db.Query($"SELECT * FROM {_cfg.Table} WHERE id=@id", "@id", _id.Value);
            if (dt.Rows.Count > 0) row = dt.Rows[0];
        }
        foreach (var (f, c) in _controls)
        {
            object v = row != null && !f.Virtual && f.Type != FieldType.Password && row.Table.Columns.Contains(f.Column)
                ? row[f.Column] : f.Default;
            if (v is DBNull) v = null;
            switch (c)
            {
                case NumericUpDown n:
                    n.Value = Math.Clamp(v == null ? 0 : Convert.ToDecimal(v), n.Minimum, n.Maximum); break;
                case CheckBox ch:
                    ch.Checked = v != null && Convert.ToInt64(v) == 1; break;
                case ComboBox cb:
                    if (v != null) cb.SelectedValue = Convert.ToInt64(v);
                    else if (cb.Items.Count > 0) cb.SelectedIndex = 0;
                    break;
                case TextBox t:
                    t.Text = f.Type == FieldType.Password ? "" : Convert.ToString(v) ?? ""; break;
            }
        }
    }

    protected override bool OnAccept()
    {
        var values = new Dictionary<string, object>();
        foreach (var (f, c) in _controls)
        {
            object v = c switch
            {
                NumericUpDown n => f.Type == FieldType.Integer ? (object)(long)n.Value : n.Value,
                CheckBox ch => ch.Checked ? 1L : 0L,
                ComboBox cb => cb.SelectedValue == null ? null : Convert.ToInt64(cb.SelectedValue),
                TextBox t => f.Type == FieldType.Password ? t.Text : t.Text.Trim(),
                _ => null,
            };
            bool empty = v == null || (v is string s && s.Length == 0);
            bool required = f.Required && !(f.Type == FieldType.Password && _id != null);
            if (required && empty)
            {
                Ui.Warn($"El campo \"{f.Label}\" es obligatorio.");
                c.Focus();
                return false;
            }
            values[f.Column] = v;
        }

        var err = _cfg.Validate?.Invoke(values, _id);
        if (err != null) { Ui.Warn(err); return false; }

        // Columnas reales a guardar
        var cols = new Dictionary<string, object>();
        foreach (var f in _controls.Keys)
        {
            if (f.Virtual) continue;
            if (f.Type == FieldType.Password)
            {
                var pwd = (string)values[f.Column];
                if (string.IsNullOrEmpty(pwd)) continue;
                var (hash, salt) = PasswordHasher.Hash(pwd);
                cols["hash"] = hash;
                cols["salt"] = salt;
                continue;
            }
            cols[f.Column] = values[f.Column];
        }

        try
        {
            Db.Tx((c, tx) =>
            {
                var args = cols.SelectMany(kv => new object[] { "@" + kv.Key, kv.Value }).ToList();
                if (_id == null)
                {
                    var sql = $"INSERT INTO {_cfg.Table} ({string.Join(",", cols.Keys)}) VALUES ({string.Join(",", cols.Keys.Select(k => "@" + k))})";
                    SavedId = Db.Insert(c, tx, sql, args.ToArray());
                }
                else
                {
                    args.Add("@id"); args.Add(_id.Value);
                    var sql = $"UPDATE {_cfg.Table} SET {string.Join(",", cols.Keys.Select(k => $"{k}=@{k}"))} WHERE id=@id";
                    Db.Exec(c, tx, sql, args.ToArray());
                    SavedId = _id.Value;
                }
                _cfg.AfterSave?.Invoke(c, tx, SavedId, _id == null, values);
                var nombre = values.TryGetValue("nombre", out var n) ? n : "";
                Audit.Log(c, tx, (_id == null ? "Crear " : "Editar ") + _cfg.Entity,
                    $"#{SavedId} {nombre}" + (cols.ContainsKey("hash") ? " · contraseña asignada" : ""));
            });
            Ui.Toast(_id == null ? $"{char.ToUpper(_cfg.Entity[0])}{_cfg.Entity[1..]} creado." : "Cambios guardados.");
        }
        catch (Exception ex) when (Db.IsUniqueViolation(ex))
        {
            Ui.Warn("Ya existe un registro con ese valor (código o usuario duplicado).");
            return false;
        }
        catch (Exception ex)
        {
            Ui.Error("No se pudo guardar:\n" + ex.Message);
            return false;
        }
        return true;
    }
}
