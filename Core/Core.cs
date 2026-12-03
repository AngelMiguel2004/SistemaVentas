using System.Security.Cryptography;

namespace SistemaVentas;

/// <summary>Catálogo de permisos (módulos) que se pueden asignar a un rol.</summary>
public static class Permisos
{
    public static readonly (string Clave, string Nombre)[] Todos =
    {
        ("dashboard", "Consultar dashboard"),
        ("ventas", "Registrar ventas"),
        ("caja", "Abrir y cerrar caja"),
        ("historial", "Consultar historial de ventas"),
        ("historial_todas", "Ver ventas y cajas de todos los usuarios"),
        ("anular_ventas", "Anular ventas"),
        ("clientes", "Gestionar clientes"),
        ("productos", "Gestionar productos"),
        ("categorias", "Gestionar categorías"),
        ("proveedores", "Gestionar proveedores"),
        ("compras", "Registrar compras"),
        ("inventario", "Controlar inventario"),
        ("ajuste_inventario", "Ajustar existencias"),
        ("reportes", "Consultar reportes"),
        ("usuarios", "Administrar usuarios"),
        ("roles", "Administrar roles y permisos"),
        ("auditoria", "Consultar bitácora de auditoría"),
        ("configuracion", "Configuración del sistema"),
    };

    public static readonly string[] CajeroPorDefecto = { "dashboard", "ventas", "caja", "historial", "clientes" };

    /// <summary>Permisos que el rol Administrador (id 1) nunca puede perder, para evitar bloqueos.</summary>
    public static readonly string[] Protegidos = { "usuarios", "roles" };
}

public static class Session
{
    static HashSet<string> _permisos = new();
    public static long UserId { get; private set; }
    public static string Nombre { get; private set; } = "";
    public static string Usuario { get; private set; } = "";
    public static long RolId { get; private set; }
    public static string Rol { get; private set; } = "";
    public static bool MustChangePassword { get; set; }
    public static DateTime Inicio { get; private set; }

    public static void Start(long id, string nombre, string usuario, long rolId, string rol)
    {
        UserId = id; Nombre = nombre; Usuario = usuario; RolId = rolId; Rol = rol; Inicio = DateTime.Now;
        _permisos = Db.Query("SELECT modulo FROM rol_permisos WHERE rol_id=@r", "@r", rolId)
            .Rows.Cast<DataRow>().Select(r => (string)r[0]).ToHashSet();
    }

    public static void End()
    {
        UserId = 0; Nombre = Usuario = Rol = ""; RolId = 0; _permisos = new(); MustChangePassword = false;
    }

    public static bool Can(string modulo) => _permisos.Contains(modulo);

    public static string Initials =>
        string.Concat(Nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
}

public static class PasswordHasher
{
    const int Iterations = 100_000;

    public static (string Hash, string Salt) Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, string hash, string salt)
    {
        var computed = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(salt), Iterations, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(computed, Convert.FromBase64String(hash));
    }
}

public static class Auth
{
    /// <summary>Devuelve null si el inicio de sesión fue correcto, o el mensaje de error.</summary>
    public static string Login(string usuario, string password)
    {
        const string invalid = "Usuario o contraseña incorrectos.";
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(password)) return "Ingrese usuario y contraseña.";

        var dt = Db.Query("""
            SELECT u.id, u.nombre, u.usuario, u.hash, u.salt, u.rol_id, u.activo, u.debe_cambiar, r.nombre AS rol
            FROM usuarios u JOIN roles r ON r.id = u.rol_id WHERE u.usuario = @u
            """, "@u", usuario.Trim());
        if (dt.Rows.Count == 0)
        {
            Audit.Log("Intento de acceso fallido", $"Usuario inexistente: {usuario.Trim()}", usuario.Trim());
            return invalid;
        }

        var r = dt.Rows[0];
        if (!PasswordHasher.Verify(password, (string)r["hash"], (string)r["salt"]))
        {
            Audit.Log("Intento de acceso fallido", "Contraseña incorrecta", (string)r["usuario"]);
            return invalid;
        }
        if (Convert.ToInt64(r["activo"]) == 0) return "El usuario está inactivo. Contacte al administrador.";

        Session.Start((long)r["id"], (string)r["nombre"], (string)r["usuario"], (long)r["rol_id"], (string)r["rol"]);
        Session.MustChangePassword = Convert.ToInt64(r["debe_cambiar"]) == 1;
        Audit.Log("Inicio de sesión", $"Rol: {r["rol"]}");
        return null;
    }

    public static string ChangePassword(long userId, string actual, string nueva)
    {
        var dt = Db.Query("SELECT hash, salt FROM usuarios WHERE id=@id", "@id", userId);
        if (dt.Rows.Count == 0) return "Usuario no encontrado.";
        if (!PasswordHasher.Verify(actual, (string)dt.Rows[0]["hash"], (string)dt.Rows[0]["salt"]))
            return "La contraseña actual no es correcta.";
        var err = PasswordPolicy(nueva);
        if (err != null) return err;
        if (nueva == actual) return "La nueva contraseña debe ser distinta de la actual.";
        var (hash, salt) = PasswordHasher.Hash(nueva);
        Db.Exec("UPDATE usuarios SET hash=@h, salt=@s, debe_cambiar=0 WHERE id=@id", "@h", hash, "@s", salt, "@id", userId);
        Session.MustChangePassword = false;
        Audit.Log("Cambio de contraseña");
        return null;
    }

    /// <summary>Mínimo 6 caracteres, con al menos una letra y un número.</summary>
    public static string PasswordPolicy(string pwd)
    {
        if (string.IsNullOrEmpty(pwd) || pwd.Length < 6) return "La contraseña debe tener al menos 6 caracteres.";
        if (!pwd.Any(char.IsLetter) || !pwd.Any(char.IsDigit)) return "La contraseña debe combinar letras y números.";
        return null;
    }
}

public static class AppSettings
{
    public static string Get(string key, string def = "")
    {
        var v = Db.Scalar("SELECT valor FROM configuracion WHERE clave=@k", "@k", key);
        return v == null || v is DBNull ? def : (string)v;
    }

    public static bool Flag(string key, bool def = false) => Get(key, def ? "1" : "0") == "1";

    public static void Set(string key, string value)
        => Db.Exec("INSERT INTO configuracion(clave, valor) VALUES(@k,@v) ON CONFLICT(clave) DO UPDATE SET valor=excluded.valor",
            "@k", key, "@v", value);

    public static decimal ItbisPct =>
        decimal.TryParse(Get("itbis_pct", "18"), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 18m;

    public static string Moneda => Get("moneda", "RD$");

    // Tema: global (pantalla de inicio de sesión) y por usuario
    public static bool DarkGlobal => Get("tema", "claro") == "oscuro";
    public static bool DarkFor(long userId) => Get($"tema_usuario_{userId}", Get("tema", "claro")) == "oscuro";
    public static void SaveTheme(long userId, bool dark)
    {
        Set($"tema_usuario_{userId}", dark ? "oscuro" : "claro");
        Set("tema", dark ? "oscuro" : "claro");
    }
}

public static class Fmt
{
    static readonly CultureInfo Num = CultureInfo.GetCultureInfo("en-US");
    public static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-DO");
    static string _moneda;

    public static void ResetCache() => _moneda = null;
    public static string Money(decimal v) => (v < 0 ? "- " : "") + $"{_moneda ??= AppSettings.Moneda} {Math.Abs(v).ToString("N2", Num)}";
    public static string N2(decimal v) => v.ToString("N2", Num);
    public static string DayStart(DateTime d) => d.Date.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture);
    public static string DayEnd(DateTime d) => d.Date.ToString("yyyy-MM-dd 23:59:59", CultureInfo.InvariantCulture);
}

/// <summary>Bitácora de auditoría: quién hizo qué y cuándo.</summary>
public static class Audit
{
    public static void Log(string accion, string detalle = "", string usuario = null)
    {
        try
        {
            Db.Exec("INSERT INTO auditoria(fecha, usuario_id, usuario, accion, detalle) VALUES(@f,@u,@n,@a,@d)",
                "@f", DateTime.Now, "@u", Session.UserId == 0 ? null : Session.UserId,
                "@n", usuario ?? Session.Usuario, "@a", accion, "@d", detalle);
        }
        catch { /* la auditoría nunca debe interrumpir la operación */ }
    }

    public static void Log(SqliteConnection c, SqliteTransaction tx, string accion, string detalle = "")
        => Db.Exec(c, tx, "INSERT INTO auditoria(fecha, usuario_id, usuario, accion, detalle) VALUES(@f,@u,@n,@a,@d)",
            "@f", DateTime.Now, "@u", Session.UserId == 0 ? null : Session.UserId, "@n", Session.Usuario, "@a", accion, "@d", detalle);
}

/// <summary>Toda modificación de existencias pasa por aquí para dejar registro en el kardex.</summary>
public static class Inventory
{
    public static int Move(SqliteConnection c, SqliteTransaction tx, long productoId, int delta, string tipo, string referencia)
    {
        var dt = Db.Query(c, tx, "SELECT nombre, stock FROM productos WHERE id=@id", "@id", productoId);
        if (dt.Rows.Count == 0) throw new InvalidOperationException("Producto no encontrado.");
        int stock = Convert.ToInt32(dt.Rows[0]["stock"]);
        int nuevo = stock + delta;
        if (nuevo < 0)
            throw new InvalidOperationException($"Stock insuficiente para \"{dt.Rows[0]["nombre"]}\". Disponible: {stock}.");

        Db.Exec(c, tx, "UPDATE productos SET stock=@s WHERE id=@id", "@s", nuevo, "@id", productoId);
        Db.Exec(c, tx, """
            INSERT INTO movimientos(fecha, producto_id, tipo, cantidad, stock_resultante, referencia, usuario_id)
            VALUES(@f,@p,@t,@c,@s,@r,@u)
            """,
            "@f", DateTime.Now, "@p", productoId, "@t", tipo, "@c", delta, "@s", nuevo, "@r", referencia,
            "@u", Session.UserId == 0 ? null : Session.UserId);
        return nuevo;
    }
}
