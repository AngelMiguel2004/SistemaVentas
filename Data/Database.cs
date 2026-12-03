namespace SistemaVentas;

public static class AppPaths
{
    public static readonly string Root =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SistemaVentas");

    public static string DatabaseFile => Path.Combine(Root, "ventas.db");
    public static string Facturas => Ensure(Path.Combine(Root, "Facturas"));
    public static string Reportes => Ensure(Path.Combine(Root, "Reportes"));
    public static string Cierres => Ensure(Path.Combine(Root, "Cierres de caja"));
    public static string Respaldos => Ensure(Path.Combine(Root, "Respaldos"));
    public static string Logo => Path.Combine(Root, "logo.png");

    static string Ensure(string p) { Directory.CreateDirectory(p); return p; }
}

/// <summary>Crea el esquema, aplica migraciones y carga los datos iniciales.</summary>
public static class Database
{
    const string Ddl = """
        CREATE TABLE IF NOT EXISTS roles(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre TEXT NOT NULL UNIQUE COLLATE NOCASE);

        CREATE TABLE IF NOT EXISTS rol_permisos(
            rol_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE,
            modulo TEXT NOT NULL,
            PRIMARY KEY(rol_id, modulo));

        CREATE TABLE IF NOT EXISTS usuarios(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre TEXT NOT NULL,
            usuario TEXT NOT NULL UNIQUE COLLATE NOCASE,
            hash TEXT NOT NULL,
            salt TEXT NOT NULL,
            rol_id INTEGER NOT NULL REFERENCES roles(id),
            activo INTEGER NOT NULL DEFAULT 1,
            creado TEXT NOT NULL DEFAULT (datetime('now','localtime')));

        CREATE TABLE IF NOT EXISTS categorias(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre TEXT NOT NULL,
            descripcion TEXT,
            activo INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE IF NOT EXISTS productos(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            codigo TEXT NOT NULL UNIQUE COLLATE NOCASE,
            nombre TEXT NOT NULL,
            categoria_id INTEGER REFERENCES categorias(id),
            precio_compra REAL NOT NULL DEFAULT 0,
            precio_venta REAL NOT NULL DEFAULT 0,
            stock INTEGER NOT NULL DEFAULT 0,
            stock_minimo INTEGER NOT NULL DEFAULT 0,
            aplica_itbis INTEGER NOT NULL DEFAULT 1,
            activo INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE IF NOT EXISTS clientes(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre TEXT NOT NULL,
            documento TEXT,
            telefono TEXT,
            email TEXT,
            direccion TEXT,
            activo INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE IF NOT EXISTS proveedores(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            nombre TEXT NOT NULL,
            rnc TEXT,
            contacto TEXT,
            telefono TEXT,
            email TEXT,
            direccion TEXT,
            activo INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE IF NOT EXISTS compras(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            fecha TEXT NOT NULL,
            proveedor_id INTEGER NOT NULL REFERENCES proveedores(id),
            usuario_id INTEGER NOT NULL REFERENCES usuarios(id),
            documento TEXT,
            total REAL NOT NULL DEFAULT 0);

        CREATE TABLE IF NOT EXISTS compra_detalle(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            compra_id INTEGER NOT NULL REFERENCES compras(id) ON DELETE CASCADE,
            producto_id INTEGER NOT NULL REFERENCES productos(id),
            cantidad INTEGER NOT NULL,
            costo REAL NOT NULL,
            subtotal REAL NOT NULL);

        CREATE TABLE IF NOT EXISTS ventas(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            numero TEXT UNIQUE,
            fecha TEXT NOT NULL,
            cliente_id INTEGER NOT NULL REFERENCES clientes(id),
            usuario_id INTEGER NOT NULL REFERENCES usuarios(id),
            subtotal REAL NOT NULL,
            descuento REAL NOT NULL,
            itbis REAL NOT NULL,
            total REAL NOT NULL,
            descuento_global_pct REAL NOT NULL DEFAULT 0,
            itbis_pct REAL NOT NULL DEFAULT 18,
            metodo_pago TEXT NOT NULL,
            recibido REAL NOT NULL DEFAULT 0,
            cambio REAL NOT NULL DEFAULT 0,
            estado TEXT NOT NULL DEFAULT 'Completada',
            anulada_por INTEGER REFERENCES usuarios(id),
            fecha_anulacion TEXT,
            motivo_anulacion TEXT);

        CREATE TABLE IF NOT EXISTS venta_detalle(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            venta_id INTEGER NOT NULL REFERENCES ventas(id) ON DELETE CASCADE,
            producto_id INTEGER NOT NULL REFERENCES productos(id),
            descripcion TEXT NOT NULL,
            cantidad INTEGER NOT NULL,
            precio REAL NOT NULL,
            costo REAL NOT NULL DEFAULT 0,
            descuento_pct REAL NOT NULL DEFAULT 0,
            descuento REAL NOT NULL DEFAULT 0,
            itbis REAL NOT NULL DEFAULT 0,
            total REAL NOT NULL);

        CREATE TABLE IF NOT EXISTS movimientos(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            fecha TEXT NOT NULL,
            producto_id INTEGER NOT NULL REFERENCES productos(id),
            tipo TEXT NOT NULL,
            cantidad INTEGER NOT NULL,
            stock_resultante INTEGER NOT NULL,
            referencia TEXT,
            usuario_id INTEGER REFERENCES usuarios(id));

        CREATE TABLE IF NOT EXISTS configuracion(
            clave TEXT PRIMARY KEY,
            valor TEXT);

        CREATE TABLE IF NOT EXISTS cajas(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            usuario_id INTEGER NOT NULL REFERENCES usuarios(id),
            apertura TEXT NOT NULL,
            fondo REAL NOT NULL DEFAULT 0,
            cierre TEXT,
            efectivo_esperado REAL,
            efectivo_contado REAL,
            diferencia REAL,
            total_ventas REAL,
            notas TEXT,
            estado TEXT NOT NULL DEFAULT 'Abierta');

        CREATE TABLE IF NOT EXISTS caja_movimientos(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            caja_id INTEGER NOT NULL REFERENCES cajas(id),
            fecha TEXT NOT NULL,
            tipo TEXT NOT NULL,
            monto REAL NOT NULL,
            motivo TEXT,
            usuario_id INTEGER REFERENCES usuarios(id));

        CREATE TABLE IF NOT EXISTS ncf_secuencias(
            tipo TEXT PRIMARY KEY,
            descripcion TEXT NOT NULL,
            siguiente INTEGER NOT NULL DEFAULT 1,
            hasta INTEGER NOT NULL DEFAULT 0,
            vencimiento TEXT,
            requiere_rnc INTEGER NOT NULL DEFAULT 0,
            activo INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE IF NOT EXISTS auditoria(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            fecha TEXT NOT NULL,
            usuario_id INTEGER,
            usuario TEXT,
            accion TEXT NOT NULL,
            detalle TEXT);

        CREATE INDEX IF NOT EXISTS ix_ventas_fecha ON ventas(fecha);
        CREATE INDEX IF NOT EXISTS ix_compras_fecha ON compras(fecha);
        CREATE INDEX IF NOT EXISTS ix_mov_producto ON movimientos(producto_id, fecha);
        CREATE INDEX IF NOT EXISTS ix_vdet_venta ON venta_detalle(venta_id);
        CREATE INDEX IF NOT EXISTS ix_auditoria_fecha ON auditoria(fecha);
        CREATE INDEX IF NOT EXISTS ix_cajamov_caja ON caja_movimientos(caja_id);
        """;

    public static void Initialize(string path = null)
    {
        Directory.CreateDirectory(AppPaths.Root);
        Db.Configure(path ?? AppPaths.DatabaseFile);
        using var c = Db.Open();
        Db.Exec(c, null, "PRAGMA journal_mode=WAL;");
        Db.Exec(c, null, Ddl);
        Migrate(c);
        if (Convert.ToInt64(Db.Scalar(c, null, "SELECT COUNT(*) FROM roles")) == 0)
            Seed(c);
        SeedDefaults(c);
    }

    // ---------- Migraciones (bases de datos creadas con versiones anteriores) ----------
    static void Migrate(SqliteConnection c)
    {
        AddColumn(c, "usuarios", "debe_cambiar", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(c, "ventas", "ncf", "TEXT");
        AddColumn(c, "ventas", "tipo_ncf", "TEXT");
        AddColumn(c, "ventas", "ncf_vence", "TEXT");
        AddColumn(c, "ventas", "caja_id", "INTEGER REFERENCES cajas(id)");
        Db.Exec(c, null, "CREATE INDEX IF NOT EXISTS ix_ventas_caja ON ventas(caja_id)");

        // El Administrador siempre tiene todos los permisos nuevos
        foreach (var p in Permisos.Todos)
            Db.Exec(c, null, "INSERT OR IGNORE INTO rol_permisos(rol_id, modulo) SELECT 1, @m WHERE EXISTS(SELECT 1 FROM roles WHERE id=1)", "@m", p.Clave);

        // v2: quien vende necesita manejar su caja
        if (Db.Scalar(c, null, "SELECT valor FROM configuracion WHERE clave='migracion_v2'") == null)
        {
            Db.Exec(c, null, "INSERT OR IGNORE INTO rol_permisos(rol_id, modulo) SELECT rol_id, 'caja' FROM rol_permisos WHERE modulo='ventas'");
            Db.Exec(c, null, "INSERT INTO configuracion(clave, valor) VALUES('migracion_v2','1')");
        }
    }

    static void AddColumn(SqliteConnection c, string table, string column, string definition)
    {
        var cols = Db.Query(c, null, $"PRAGMA table_info({table})").Rows.Cast<DataRow>().Select(r => (string)r["name"]);
        if (!cols.Contains(column, StringComparer.OrdinalIgnoreCase))
            Db.Exec(c, null, $"ALTER TABLE {table} ADD COLUMN {column} {definition}");
    }

    /// <summary>Valores por defecto que se agregan sin sobrescribir lo que el usuario configuró.</summary>
    static void SeedDefaults(SqliteConnection c)
    {
        var cfg = new Dictionary<string, string>
        {
            ["empresa_nombre"] = "Mi Empresa, S.R.L.",
            ["empresa_rnc"] = "000-00000-0",
            ["empresa_direccion"] = "Av. Principal #1, Santo Domingo",
            ["empresa_telefono"] = "(809) 000-0000",
            ["empresa_email"] = "ventas@miempresa.com",
            ["itbis_pct"] = "18",
            ["moneda"] = "RD$",
            ["prefijo_factura"] = "FAC-",
            ["mensaje_factura"] = "¡Gracias por su compra! No se aceptan devoluciones después de 30 días.",
            ["usar_ncf"] = "1",
            ["requerir_caja"] = "1",
            ["formato_factura"] = "Carta",
            ["respaldo_automatico"] = "1",
            ["respaldos_conservar"] = "15",
            ["tema"] = "claro",
        };
        foreach (var kv in cfg)
            Db.Exec(c, null, "INSERT OR IGNORE INTO configuracion(clave, valor) VALUES(@k,@v)", "@k", kv.Key, "@v", kv.Value);

        var vence = new DateTime(DateTime.Today.Year + 1, 12, 31).ToString("yyyy-MM-dd");
        var ncf = new (string tipo, string desc, int hasta, int rnc, int activo)[]
        {
            ("B01", "Factura de Crédito Fiscal", 500, 1, 1),
            ("B02", "Factura de Consumo", 5000, 0, 1),
            ("B14", "Régimen Especial", 100, 1, 0),
            ("B15", "Gubernamental", 100, 1, 0),
        };
        foreach (var n in ncf)
            Db.Exec(c, null, """
                INSERT OR IGNORE INTO ncf_secuencias(tipo, descripcion, siguiente, hasta, vencimiento, requiere_rnc, activo)
                VALUES(@t,@d,1,@h,@v,@r,@a)
                """, "@t", n.tipo, "@d", n.desc, "@h", n.hasta, "@v", vence, "@r", n.rnc, "@a", n.activo);
    }

    static void Seed(SqliteConnection c)
    {
        using var tx = c.BeginTransaction();

        long admin = Db.Insert(c, tx, "INSERT INTO roles(nombre) VALUES('Administrador')");
        long cajero = Db.Insert(c, tx, "INSERT INTO roles(nombre) VALUES('Cajero')");
        foreach (var p in Permisos.Todos)
            Db.Exec(c, tx, "INSERT INTO rol_permisos(rol_id, modulo) VALUES(@r,@m)", "@r", admin, "@m", p.Clave);
        foreach (var m in Permisos.CajeroPorDefecto)
            Db.Exec(c, tx, "INSERT INTO rol_permisos(rol_id, modulo) VALUES(@r,@m)", "@r", cajero, "@m", m);

        // Usuarios iniciales: deben cambiar la contraseña en el primer inicio de sesión
        AddUser(c, tx, "Administrador del sistema", "admin", "admin123", admin);
        AddUser(c, tx, "Cajero principal", "cajero", "cajero123", cajero);

        Db.Exec(c, tx, "INSERT INTO clientes(nombre, documento) VALUES('Consumidor Final', '')");
        Db.Exec(c, tx, "INSERT INTO clientes(nombre, documento, telefono, email, direccion) VALUES('Juan Pérez','001-1234567-8','(809) 555-1234','juan@correo.com','Santiago')");
        Db.Exec(c, tx, "INSERT INTO clientes(nombre, documento, telefono, email, direccion) VALUES('Comercial López, S.R.L.','131-12345-6','(809) 555-9876','compras@lopez.com','Santo Domingo')");

        Db.Exec(c, tx, "INSERT INTO proveedores(nombre, rnc, contacto, telefono, email, direccion) VALUES('Distribuidora Nacional','101-00000-1','María Gómez','(809) 222-3333','ventas@dinac.com','Santo Domingo')");
        Db.Exec(c, tx, "INSERT INTO proveedores(nombre, rnc, contacto, telefono, email, direccion) VALUES('Importadora del Caribe','102-00000-2','Pedro Díaz','(809) 444-5555','pedidos@impcaribe.com','La Romana')");

        long bebidas = Db.Insert(c, tx, "INSERT INTO categorias(nombre, descripcion) VALUES('Bebidas','Refrescos, jugos y agua')");
        long alimentos = Db.Insert(c, tx, "INSERT INTO categorias(nombre, descripcion) VALUES('Alimentos','Productos comestibles')");
        long limpieza = Db.Insert(c, tx, "INSERT INTO categorias(nombre, descripcion) VALUES('Limpieza','Artículos de limpieza')");

        var productos = new (string cod, string nom, long cat, decimal costo, decimal precio, int stock, int min, bool itbis)[]
        {
            ("750100", "Agua natural 500 ml", bebidas, 12, 20, 120, 24, true),
            ("750101", "Refresco cola 2 L", bebidas, 65, 95, 48, 12, true),
            ("750102", "Jugo de naranja 1 L", bebidas, 70, 110, 30, 10, true),
            ("750200", "Arroz selecto 5 lb", alimentos, 140, 185, 60, 15, false),
            ("750201", "Habichuelas rojas 1 lb", alimentos, 55, 80, 8, 10, false),
            ("750202", "Aceite vegetal 1 L", alimentos, 160, 225, 25, 8, true),
            ("750300", "Detergente en polvo 1 kg", limpieza, 120, 175, 20, 6, true),
            ("750301", "Cloro 1 galón", limpieza, 75, 115, 4, 6, true),
        };
        foreach (var p in productos)
        {
            long id = Db.Insert(c, tx,
                "INSERT INTO productos(codigo,nombre,categoria_id,precio_compra,precio_venta,stock_minimo,aplica_itbis) VALUES(@c,@n,@cat,@pc,@pv,@min,@it)",
                "@c", p.cod, "@n", p.nom, "@cat", p.cat, "@pc", p.costo, "@pv", p.precio, "@min", p.min, "@it", p.itbis);
            Inventory.Move(c, tx, id, p.stock, "Entrada", "Inventario inicial");
        }

        tx.Commit();
    }

    static void AddUser(SqliteConnection c, SqliteTransaction tx, string nombre, string usuario, string pwd, long rol)
    {
        var (hash, salt) = PasswordHasher.Hash(pwd);
        Db.Exec(c, tx, "INSERT INTO usuarios(nombre, usuario, hash, salt, rol_id, debe_cambiar) VALUES(@n,@u,@h,@s,@r,1)",
            "@n", nombre, "@u", usuario, "@h", hash, "@s", salt, "@r", rol);
    }

    // ---------- Respaldos ----------
    public static void Backup(string destino)
    {
        if (File.Exists(destino)) File.Delete(destino);
        using var src = Db.Open();
        using var dst = new SqliteConnection($"Data Source={destino};Pooling=False");
        dst.Open();
        src.BackupDatabase(dst);
    }

    /// <summary>Un respaldo por día al iniciar el programa; conserva los N más recientes.</summary>
    public static string AutoBackup()
    {
        if (!AppSettings.Flag("respaldo_automatico", true)) return null;
        var file = Path.Combine(AppPaths.Respaldos, $"ventas_{DateTime.Today:yyyyMMdd}.db");
        if (File.Exists(file)) return null;
        Backup(file);
        AppSettings.Set("ultimo_respaldo", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        int keep = int.TryParse(AppSettings.Get("respaldos_conservar", "15"), out var k) ? Math.Max(k, 1) : 15;
        foreach (var old in Directory.GetFiles(AppPaths.Respaldos, "ventas_*.db").OrderByDescending(f => f).Skip(keep))
            try { File.Delete(old); } catch { }
        return file;
    }
}
