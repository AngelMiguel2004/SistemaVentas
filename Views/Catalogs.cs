using System.Text.RegularExpressions;

namespace SistemaVentas;

/// <summary>Definiciones de los catálogos que usan la pantalla genérica CrudView.</summary>
public static class Catalogs
{
    static string CheckEmail(Dictionary<string, object> v)
    {
        var email = v.TryGetValue("email", out var e) ? e as string : null;
        return !string.IsNullOrEmpty(email) && !Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")
            ? "El correo electrónico no es válido." : null;
    }

    public static CrudConfig Categorias() => new()
    {
        Title = "Categorías",
        Subtitle = "Clasificación de los productos",
        Entity = "categoría",
        Table = "categorias",
        ListSql = """
            SELECT c.id, c.nombre AS "Categoría", IFNULL(c.descripcion,'') AS "Descripción",
                   (SELECT COUNT(*) FROM productos p WHERE p.categoria_id=c.id AND p.activo=1) AS "Productos"
            FROM categorias c WHERE c.activo=1 AND c.nombre LIKE @q ORDER BY c.nombre
            """,
        Fields =
        {
            new("nombre", "Nombre") { Required = true, MaxLength = 80 },
            new("descripcion", "Descripción", FieldType.Multiline),
        },
        CanDelete = id => Convert.ToInt64(Db.Scalar("SELECT COUNT(*) FROM productos WHERE categoria_id=@id AND activo=1", "@id", id)) > 0
            ? "No se puede eliminar: hay productos activos en esta categoría." : null,
    };

    public static CrudConfig Productos() => new()
    {
        Title = "Productos",
        Subtitle = "Catálogo de productos, precios e ITBIS",
        Entity = "producto",
        Table = "productos",
        ListSql = """
            SELECT p.id, p.codigo AS "Código", p.nombre AS "Producto", IFNULL(c.nombre,'—') AS "Categoría",
                   p.precio_compra AS "Costo", p.precio_venta AS "Precio venta", p.stock AS "Stock",
                   p.stock_minimo AS "Stock mín.", CASE p.aplica_itbis WHEN 1 THEN 'Gravado' ELSE 'Exento' END AS "ITBIS"
            FROM productos p LEFT JOIN categorias c ON c.id=p.categoria_id
            WHERE p.activo=1 AND (p.nombre LIKE @q OR p.codigo LIKE @q OR c.nombre LIKE @q)
            ORDER BY p.nombre
            """,
        Fields =
        {
            new("codigo", "Código / código de barras") { Required = true, MaxLength = 40 },
            new("nombre", "Nombre del producto") { Required = true, MaxLength = 120 },
            new("categoria_id", "Categoría", FieldType.Lookup) { Required = true, LookupSql = "SELECT id, nombre FROM categorias WHERE activo=1 ORDER BY nombre" },
            new("precio_compra", "Precio de compra (costo)", FieldType.Decimal),
            new("precio_venta", "Precio de venta (sin ITBIS)", FieldType.Decimal) { Required = true },
            new("stock_minimo", "Stock mínimo (alerta)", FieldType.Integer) { Default = 5L },
            new("stock_inicial", "Stock inicial", FieldType.Integer) { InsertOnly = true, Virtual = true, Default = 0L },
            new("aplica_itbis", "Producto gravado con ITBIS", FieldType.Check) { Default = 1L },
        },
        Validate = (v, _) =>
        {
            var compra = Convert.ToDecimal(v["precio_compra"]);
            var venta = Convert.ToDecimal(v["precio_venta"]);
            if (venta <= 0) return "El precio de venta debe ser mayor que cero.";
            if (venta < compra) return "El precio de venta no puede ser menor que el costo.";
            return null;
        },
        AfterSave = (c, tx, id, isNew, v) =>
        {
            if (isNew && v.TryGetValue("stock_inicial", out var s) && Convert.ToInt64(s) > 0)
                Inventory.Move(c, tx, id, Convert.ToInt32(s), "Entrada", "Inventario inicial");
        },
        CanDelete = _ => null,
    };

    public static CrudConfig Clientes() => new()
    {
        Title = "Clientes",
        Subtitle = "Registro de clientes para facturación",
        Entity = "cliente",
        Table = "clientes",
        ListSql = """
            SELECT id, nombre AS "Nombre / Razón social", IFNULL(documento,'') AS "Cédula / RNC", IFNULL(telefono,'') AS "Teléfono",
                   IFNULL(email,'') AS "Correo", IFNULL(direccion,'') AS "Dirección"
            FROM clientes WHERE activo=1 AND (nombre LIKE @q OR documento LIKE @q OR telefono LIKE @q)
            ORDER BY id=1 DESC, nombre
            """,
        Fields =
        {
            new("nombre", "Nombre o razón social") { Required = true, MaxLength = 120 },
            new("documento", "Cédula / RNC") { MaxLength = 20 },
            new("telefono", "Teléfono") { MaxLength = 30 },
            new("email", "Correo electrónico") { MaxLength = 100 },
            new("direccion", "Dirección", FieldType.Multiline),
        },
        Validate = (v, _) => CheckEmail(v),
        CanDelete = id => id == 1 ? "\"Consumidor Final\" no se puede eliminar." : null,
    };

    public static CrudConfig Proveedores() => new()
    {
        Title = "Proveedores",
        Subtitle = "Empresas a las que se realizan compras",
        Entity = "proveedor",
        Table = "proveedores",
        ListSql = """
            SELECT id, nombre AS "Proveedor", IFNULL(rnc,'') AS "RNC", IFNULL(contacto,'') AS "Contacto",
                   IFNULL(telefono,'') AS "Teléfono", IFNULL(email,'') AS "Correo", IFNULL(direccion,'') AS "Dirección"
            FROM proveedores WHERE activo=1 AND (nombre LIKE @q OR rnc LIKE @q OR contacto LIKE @q)
            ORDER BY nombre
            """,
        Fields =
        {
            new("nombre", "Nombre / razón social") { Required = true, MaxLength = 120 },
            new("rnc", "RNC") { MaxLength = 20 },
            new("contacto", "Persona de contacto") { MaxLength = 80 },
            new("telefono", "Teléfono") { MaxLength = 30 },
            new("email", "Correo electrónico") { MaxLength = 100 },
            new("direccion", "Dirección", FieldType.Multiline),
        },
        Validate = (v, _) => CheckEmail(v),
    };

    public static CrudConfig Usuarios() => new()
    {
        Title = "Usuarios",
        Subtitle = "Cuentas de acceso y rol asignado",
        Entity = "usuario",
        Table = "usuarios",
        DeleteText = "Desactivar",
        ListSql = """
            SELECT u.id, u.nombre AS "Nombre", u.usuario AS "Usuario", r.nombre AS "Rol",
                   CASE u.activo WHEN 1 THEN 'Activo' ELSE 'Inactivo' END AS "Estado", u.creado AS "Creado"
            FROM usuarios u JOIN roles r ON r.id=u.rol_id
            WHERE u.nombre LIKE @q OR u.usuario LIKE @q OR r.nombre LIKE @q
            ORDER BY u.activo DESC, u.nombre
            """,
        Fields =
        {
            new("nombre", "Nombre completo") { Required = true, MaxLength = 100 },
            new("usuario", "Nombre de usuario") { Required = true, MaxLength = 40 },
            new("password", "Contraseña (vacío = no cambiar)", FieldType.Password) { Required = true },
            new("rol_id", "Rol", FieldType.Lookup) { Required = true, LookupSql = "SELECT id, nombre FROM roles ORDER BY nombre" },
            new("activo", "Usuario activo", FieldType.Check) { Default = 1L },
            new("debe_cambiar", "Pedir cambio de contraseña en el próximo inicio de sesión", FieldType.Check) { Default = 1L },
        },
        Validate = (v, id) =>
        {
            var usuario = (string)v["usuario"];
            if (!Regex.IsMatch(usuario, @"^[A-Za-z0-9._-]{3,40}$"))
                return "El usuario debe tener 3 o más caracteres: letras, números, punto, guion o guion bajo.";
            var pwd = (string)v["password"];
            if (!string.IsNullOrEmpty(pwd) && Auth.PasswordPolicy(pwd) is string perr) return perr;
            if (id == Session.UserId && Convert.ToInt64(v["activo"]) == 0) return "No puede desactivar su propio usuario.";
            if (id == Session.UserId && Convert.ToInt64(v["rol_id"]) != Session.RolId) return "No puede cambiar su propio rol.";
            return null;
        },
        CanDelete = id => id == Session.UserId ? "No puede desactivar su propio usuario." : null,
    };
}
