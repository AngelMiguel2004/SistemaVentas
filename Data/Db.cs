namespace SistemaVentas;

/// <summary>
/// Acceso a datos SQLite. Los parámetros se pasan en pares: "@nombre", valor, "@otro", valor...
/// </summary>
public static class Db
{
    static string _connStr = "";
    public static string DbPath { get; private set; } = "";

    public static void Configure(string path)
    {
        DbPath = path;
        _connStr = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = true }.ToString();
    }

    public static SqliteConnection Open()
    {
        var c = new SqliteConnection(_connStr);
        c.Open();
        return c;
    }

    static SqliteCommand Cmd(SqliteConnection c, SqliteTransaction tx, string sql, object[] args)
    {
        if (args.Length % 2 != 0) throw new ArgumentException("Los parámetros deben ir en pares nombre/valor.");
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        for (int i = 0; i < args.Length; i += 2)
            cmd.Parameters.AddWithValue((string)args[i], ToDb(args[i + 1]));
        return cmd;
    }

    static object ToDb(object v) => v switch
    {
        null => DBNull.Value,
        decimal d => (double)d,
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        bool b => b ? 1L : 0L,
        int i => (long)i,
        _ => v
    };

    // ---------- Sin transacción ----------
    public static DataTable Query(string sql, params object[] args)
    {
        using var c = Open();
        return Query(c, null, sql, args);
    }

    public static int Exec(string sql, params object[] args)
    {
        using var c = Open();
        return Exec(c, null, sql, args);
    }

    public static object Scalar(string sql, params object[] args)
    {
        using var c = Open();
        return Scalar(c, null, sql, args);
    }

    public static decimal Dec(string sql, params object[] args)
    {
        var v = Scalar(sql, args);
        return v == null || v is DBNull ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
    }

    // ---------- Con conexión/transacción ----------
    public static int Exec(SqliteConnection c, SqliteTransaction tx, string sql, params object[] args)
    {
        using var cmd = Cmd(c, tx, sql, args);
        return cmd.ExecuteNonQuery();
    }

    public static object Scalar(SqliteConnection c, SqliteTransaction tx, string sql, params object[] args)
    {
        using var cmd = Cmd(c, tx, sql, args);
        return cmd.ExecuteScalar();
    }

    public static long Insert(SqliteConnection c, SqliteTransaction tx, string sql, params object[] args)
        => Convert.ToInt64(Scalar(c, tx, sql + " RETURNING id", args));

    public static DataTable Query(SqliteConnection c, SqliteTransaction tx, string sql, params object[] args)
    {
        using var cmd = Cmd(c, tx, sql, args);
        using var r = cmd.ExecuteReader();
        var names = new string[r.FieldCount];
        for (int i = 0; i < names.Length; i++) names[i] = r.GetName(i);

        var rows = new List<object[]>();
        while (r.Read())
        {
            var vals = new object[r.FieldCount];
            r.GetValues(vals);
            rows.Add(vals);
        }

        // Infiere el tipo de cada columna a partir de los valores (SQLite es dinámico).
        var dt = new DataTable();
        for (int i = 0; i < names.Length; i++)
        {
            bool anyString = false, anyDouble = false, anyLong = false;
            foreach (var row in rows)
            {
                switch (row[i])
                {
                    case string: anyString = true; break;
                    case double: anyDouble = true; break;
                    case long: anyLong = true; break;
                }
            }
            var t = anyString ? typeof(string) : anyDouble ? typeof(double) : anyLong ? typeof(long) : typeof(string);
            dt.Columns.Add(names[i], t);
        }

        foreach (var row in rows)
        {
            var vals = new object[row.Length];
            for (int i = 0; i < row.Length; i++)
            {
                var v = row[i];
                var t = dt.Columns[i].DataType;
                vals[i] = v == null || v is DBNull ? DBNull.Value
                    : t == typeof(string) ? Convert.ToString(v, CultureInfo.InvariantCulture)
                    : Convert.ChangeType(v, t, CultureInfo.InvariantCulture);
            }
            dt.Rows.Add(vals);
        }
        return dt;
    }

    /// <summary>Ejecuta un bloque dentro de una transacción; si algo falla se revierte todo.</summary>
    public static void Tx(Action<SqliteConnection, SqliteTransaction> work)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        work(c, tx);
        tx.Commit();
    }

    public static bool IsUniqueViolation(Exception ex)
        => ex is SqliteException se && se.SqliteErrorCode == 19 && se.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);
}
