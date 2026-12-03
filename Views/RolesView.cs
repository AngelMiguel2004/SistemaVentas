namespace SistemaVentas;

public class RolesView : ViewBase
{
    class PermItem
    {
        public string Clave = "";
        public string Nombre = "";
        public override string ToString() => Nombre;
    }

    readonly DataGridView _grid = Ui.Grid();
    readonly CheckedListBox _perms = new()
    {
        CheckOnClick = true, BorderStyle = BorderStyle.None, Font = Ui.F(10.5f), IntegralHeight = false,
        BackColor = Theme.Surface, ForeColor = Theme.Text,
    };
    readonly Label _permTitle = Ui.Lbl("Permisos", 12, true);

    public RolesView() : base("Roles y permisos", "Defina qué módulos puede usar cada rol (ej. Administrador, Cajero)")
    {
        HeaderButton("+ Nuevo rol", Theme.Success, NewRole, 130);

        foreach (var p in Permisos.Todos) _perms.Items.Add(new PermItem { Clave = p.Clave, Nombre = p.Nombre });

        // Izquierda: lista de roles
        var leftBar = Ui.Toolbar();
        var rename = Ui.GhostBtn("Renombrar", 110);
        var delete = Ui.Btn("Eliminar", Theme.Danger, 100);
        rename.Click += (_, _) => Rename();
        delete.Click += (_, _) => DeleteRole();
        leftBar.Controls.Add(rename);
        leftBar.Controls.Add(delete);
        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 10, 0) };
        var leftSurface = Ui.Surface(_grid, 4);
        left.Controls.Add(leftSurface);
        left.Controls.Add(leftBar);
        leftSurface.BringToFront();

        // Derecha: permisos
        var save = Ui.Btn("Guardar permisos", Theme.Success, 170);
        save.Click += (_, _) => SavePerms();
        var all = Ui.GhostBtn("Marcar todo", 120);
        all.Click += (_, _) => { for (int i = 0; i < _perms.Items.Count; i++) _perms.SetItemChecked(i, true); };
        var none = Ui.GhostBtn("Desmarcar todo", 130);
        none.Click += (_, _) => { for (int i = 0; i < _perms.Items.Count; i++) _perms.SetItemChecked(i, false); };
        var rightBar = Ui.Toolbar();
        rightBar.Controls.AddRange(new Control[] { save, all, none });
        var permPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(16) };
        _permTitle.Dock = DockStyle.Top;
        _permTitle.Padding = new Padding(0, 0, 0, 10);
        _perms.Dock = DockStyle.Fill;
        permPanel.Controls.Add(_perms);
        permPanel.Controls.Add(_permTitle);
        _perms.BringToFront();
        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 0, 0) };
        right.Controls.Add(permPanel);
        right.Controls.Add(rightBar);
        permPanel.BringToFront();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        layout.Controls.Add(left, 0, 0);
        layout.Controls.Add(right, 1, 0);
        Body.Controls.Add(layout);

        _grid.SelectionChanged += (_, _) => LoadPerms();
        Load += (_, _) => LoadRoles();
    }

    void LoadRoles(long? select = null)
    {
        var dt = Db.Query("""
            SELECT r.id, r.nombre AS "Rol",
                   (SELECT COUNT(*) FROM usuarios u WHERE u.rol_id=r.id AND u.activo=1) AS "Usuarios activos",
                   (SELECT COUNT(*) FROM rol_permisos p WHERE p.rol_id=r.id) AS "Permisos"
            FROM roles r ORDER BY r.id
            """);
        Ui.Bind(_grid, dt);
        if (select != null)
            foreach (DataGridViewRow row in _grid.Rows)
                if (Convert.ToInt64(((DataRowView)row.DataBoundItem)["id"]) == select)
                {
                    row.Selected = true;
                    _grid.CurrentCell = row.Cells["Rol"];
                }
        LoadPerms();
    }

    void LoadPerms()
    {
        var r = Ui.SelectedRow(_grid);
        if (r == null) return;
        _permTitle.Text = $"Permisos del rol: {r["Rol"]}";
        var set = Db.Query("SELECT modulo FROM rol_permisos WHERE rol_id=@r", "@r", r["id"])
            .Rows.Cast<DataRow>().Select(x => (string)x[0]).ToHashSet();
        for (int i = 0; i < _perms.Items.Count; i++)
            _perms.SetItemChecked(i, set.Contains(((PermItem)_perms.Items[i]).Clave));
    }

    void SavePerms()
    {
        var id = Ui.SelectedId(_grid);
        if (id == null) { Ui.Warn("Seleccione un rol."); return; }
        var claves = _perms.CheckedItems.Cast<PermItem>().Select(p => p.Clave).ToHashSet();
        if (id == 1 && !Permisos.Protegidos.All(claves.Contains))
        {
            foreach (var p in Permisos.Protegidos) claves.Add(p);
            Ui.Info("El rol Administrador conserva siempre los permisos de usuarios y roles para evitar quedar sin acceso.");
        }
        Db.Tx((c, tx) =>
        {
            Db.Exec(c, tx, "DELETE FROM rol_permisos WHERE rol_id=@r", "@r", id.Value);
            foreach (var k in claves)
                Db.Exec(c, tx, "INSERT INTO rol_permisos(rol_id, modulo) VALUES(@r,@m)", "@r", id.Value, "@m", k);
            Audit.Log(c, tx, "Permisos de rol modificados", $"Rol #{id}: {string.Join(", ", claves.OrderBy(k => k))}");
        });
        LoadRoles(id);
        Ui.Toast("Permisos guardados. Aplican en el próximo inicio de sesión.");
    }

    void NewRole()
    {
        var name = Ui.Prompt("Nuevo rol", "Nombre del rol:");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            long id = 0;
            Db.Tx((c, tx) => id = Db.Insert(c, tx, "INSERT INTO roles(nombre) VALUES(@n)", "@n", name));
            LoadRoles(id);
        }
        catch (Exception ex) when (Db.IsUniqueViolation(ex)) { Ui.Warn("Ya existe un rol con ese nombre."); }
    }

    void Rename()
    {
        var r = Ui.SelectedRow(_grid);
        if (r == null) return;
        var name = Ui.Prompt("Renombrar rol", "Nuevo nombre:", (string)r["Rol"]);
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            Db.Exec("UPDATE roles SET nombre=@n WHERE id=@id", "@n", name, "@id", r["id"]);
            LoadRoles(Convert.ToInt64(r["id"]));
        }
        catch (Exception ex) when (Db.IsUniqueViolation(ex)) { Ui.Warn("Ya existe un rol con ese nombre."); }
    }

    void DeleteRole()
    {
        var id = Ui.SelectedId(_grid);
        if (id == null) return;
        if (id == 1) { Ui.Warn("El rol Administrador no se puede eliminar."); return; }
        if (Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM usuarios WHERE rol_id=@r", "@r", id.Value)) > 0)
        {
            Ui.Warn("No se puede eliminar: hay usuarios con este rol. Reasígnelos primero.");
            return;
        }
        if (!Ui.Confirm("¿Eliminar el rol seleccionado?")) return;
        Db.Exec("DELETE FROM roles WHERE id=@id", "@id", id.Value);
        LoadRoles();
    }
}
