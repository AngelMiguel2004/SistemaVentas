global using System.Data;
global using System.Diagnostics;
global using System.Globalization;
global using Microsoft.Data.Sqlite;

namespace SistemaVentas;

static class Program
{
    public const string Version = "2.0";

    [STAThread]
    static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Audit.Log("Error inesperado", e.Exception.Message);
            Ui.Error("Ocurrió un error inesperado:\n\n" + e.Exception.Message);
        };
        ApplicationConfiguration.Initialize();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        if (args.Length == 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);

        try
        {
            Database.Initialize();
        }
        catch (Exception ex)
        {
            Ui.Error("No se pudo abrir la base de datos:\n\n" + ex.Message);
            return 1;
        }

        try { Database.AutoBackup(); }
        catch (Exception ex) { Audit.Log("Respaldo automático fallido", ex.Message); }

        while (true)
        {
            // Inicio de sesión (con el último tema usado en este equipo)
            Theme.Apply(AppSettings.DarkGlobal);
            DialogResult r;
            using (var login = new LoginForm()) r = login.ShowDialog();
            if (r == DialogResult.Retry) continue;          // cambió el tema desde el login
            if (r != DialogResult.OK) break;

            if (Session.MustChangePassword)
            {
                Theme.Apply(AppSettings.DarkFor(Session.UserId));
                using var d = new ChangePasswordDialog(forced: true);
                if (d.ShowDialog() != DialogResult.OK)
                {
                    Audit.Log("Cierre de sesión", "No completó el cambio de contraseña obligatorio");
                    Session.End();
                    continue;
                }
            }

            // Ventana principal; se reconstruye si el usuario cambia de tema
            string module = null;
            bool logout;
            while (true)
            {
                Theme.Apply(AppSettings.DarkFor(Session.UserId));
                using var main = new MainForm(module);
                Application.Run(main);
                if (main.RestartRequested) { module = main.CurrentKey; continue; }
                logout = main.LogoutRequested;
                break;
            }

            Audit.Log("Cierre de sesión");
            Session.End();
            if (!logout) break;
        }
        return 0;
    }
}
