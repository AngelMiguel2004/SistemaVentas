using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SistemaVentas;

/// <summary>Datos de la empresa que encabezan los documentos.</summary>
record Company(string Nombre, string Rnc, string Direccion, string Telefono, string Email, string Mensaje, string Logo)
{
    public static Company Load() => new(
        AppSettings.Get("empresa_nombre"), AppSettings.Get("empresa_rnc"), AppSettings.Get("empresa_direccion"),
        AppSettings.Get("empresa_telefono"), AppSettings.Get("empresa_email"), AppSettings.Get("mensaje_factura"),
        File.Exists(AppPaths.Logo) ? AppPaths.Logo : null);
}

public static class InvoicePdf
{
    static readonly QuestPDF.Infrastructure.Color Azul = Colors.Blue.Darken3;

    /// <summary>Genera la factura (carta o ticket de 80 mm según la configuración) y devuelve la ruta.</summary>
    public static string Generate(long ventaId, string outputDir = null, string previewPng = null, string formato = null)
    {
        var v = Db.Query("""
            SELECT v.*, c.nombre AS cliente, c.documento AS cli_doc, c.direccion AS cli_dir, c.telefono AS cli_tel,
                   u.nombre AS cajero, n.descripcion AS ncf_desc
            FROM ventas v JOIN clientes c ON c.id=v.cliente_id JOIN usuarios u ON u.id=v.usuario_id
            LEFT JOIN ncf_secuencias n ON n.tipo=v.tipo_ncf
            WHERE v.id=@id
            """, "@id", ventaId);
        if (v.Rows.Count == 0) throw new InvalidOperationException("Venta no encontrada.");
        var det = Db.Query("""
            SELECT p.codigo, d.descripcion, d.cantidad, d.precio, d.descuento, d.itbis, d.total
            FROM venta_detalle d JOIN productos p ON p.id=d.producto_id WHERE d.venta_id=@id ORDER BY d.id
            """, "@id", ventaId);

        var data = new InvoiceData(v.Rows[0], det, Company.Load());
        var path = Path.Combine(outputDir ?? AppPaths.Facturas, data.Numero + ".pdf");
        bool ticket = (formato ?? AppSettings.Get("formato_factura", "Carta")).StartsWith("Ticket");
        var document = ticket ? Ticket(data) : Letter(data);
        document.GeneratePdf(path);
        if (previewPng != null)
            document.GenerateImages(_ => previewPng, new ImageGenerationSettings { RasterDpi = ticket ? 160 : 110 });
        return path;
    }

    class InvoiceData
    {
        public DataRow H { get; }
        public DataTable Det { get; }
        public Company Co { get; }
        public InvoiceData(DataRow h, DataTable det, Company co) { H = h; Det = det; Co = co; }
        public string S(string col) => H[col] is DBNull ? "" : Convert.ToString(H[col]);
        public decimal D(string col) => H[col] is DBNull ? 0m : Convert.ToDecimal(H[col]);
        public static decimal D(DataRow r, string col) => r[col] is DBNull ? 0m : Convert.ToDecimal(r[col]);
        public string Numero => S("numero");
        public bool Anulada => S("estado") == "Anulada";
        public string Ncf => S("ncf");
        public string Titulo => Ncf != "" ? S("ncf_desc").ToUpper() : "FACTURA";
        public string ItbisPct => Fmt.N2(D("itbis_pct")).Replace(".00", "");
        public string VenceNcf => DateTime.TryParse(S("ncf_vence"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : "";
        public string Fecha => DateTime.TryParse(S("fecha"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy hh:mm tt") : S("fecha");
    }

    // ---------------- Formato carta ----------------
    static Document Letter(InvoiceData x) => Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.Letter);
        page.Margin(36);
        page.DefaultTextStyle(t => t.FontSize(9.5f));

        page.Header().Column(head =>
        {
            head.Item().Row(row =>
            {
                if (x.Co.Logo != null)
                    row.ConstantItem(70).PaddingRight(10).Height(60).Image(x.Co.Logo).FitArea();
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(x.Co.Nombre).FontSize(18).Bold().FontColor(Azul);
                    c.Item().Text($"RNC: {x.Co.Rnc}");
                    c.Item().Text(x.Co.Direccion);
                    c.Item().Text($"Tel.: {x.Co.Telefono}   {x.Co.Email}");
                });
                row.ConstantItem(210).Border(1).BorderColor(Azul).Padding(8).Column(c =>
                {
                    c.Item().AlignCenter().Text(x.Titulo).FontSize(x.Ncf != "" ? 11 : 16).Bold().FontColor(Azul);
                    if (x.Ncf != "")
                    {
                        c.Item().AlignCenter().Text($"NCF: {x.Ncf}").FontSize(11).Bold();
                        if (x.VenceNcf != "") c.Item().AlignCenter().Text($"Válido hasta: {x.VenceNcf}").FontSize(8);
                    }
                    c.Item().PaddingTop(4).Text($"Factura No.: {x.Numero}");
                    c.Item().Text($"Fecha: {x.Fecha}");
                    if (x.Anulada)
                        c.Item().PaddingTop(4).AlignCenter().Text("ANULADA").FontSize(14).Bold().FontColor(Colors.Red.Darken1);
                });
            });
            head.Item().PaddingTop(10).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
        });

        page.Content().PaddingTop(10).Column(col =>
        {
            col.Spacing(12);
            col.Item().Background(Colors.Grey.Lighten4).Padding(8).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("CLIENTE").FontSize(8).Bold().FontColor(Colors.Grey.Darken2);
                    c.Item().Text(x.S("cliente")).Bold();
                    if (x.S("cli_doc") != "") c.Item().Text($"RNC/Cédula: {x.S("cli_doc")}");
                    if (x.S("cli_dir") != "") c.Item().Text(x.S("cli_dir"));
                    if (x.S("cli_tel") != "") c.Item().Text($"Tel.: {x.S("cli_tel")}");
                });
                row.ConstantItem(210).Column(c =>
                {
                    c.Item().Text("DATOS DE LA VENTA").FontSize(8).Bold().FontColor(Colors.Grey.Darken2);
                    c.Item().Text($"Atendido por: {x.S("cajero")}");
                    c.Item().Text($"Forma de pago: {x.S("metodo_pago")}");
                    if (x.S("caja_id") != "") c.Item().Text($"Caja: #{x.S("caja_id")}");
                });
            });

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(58); c.RelativeColumn(); c.ConstantColumn(36); c.ConstantColumn(64);
                    c.ConstantColumn(60); c.ConstantColumn(60); c.ConstantColumn(72);
                });
                table.Header(hd =>
                {
                    foreach (var (t, right) in new[] { ("Código", false), ("Descripción", false), ("Cant.", true),
                                 ("Precio", true), ("Desc.", true), ("ITBIS", true), ("Total", true) })
                    {
                        var cell = hd.Cell().Background(Azul).PaddingVertical(5).PaddingHorizontal(4);
                        (right ? cell.AlignRight() : cell).Text(t).FontColor(Colors.White).Bold();
                    }
                });
                foreach (DataRow r in x.Det.Rows)
                {
                    Cell(table).Text(Convert.ToString(r["codigo"]));
                    Cell(table).Text(Convert.ToString(r["descripcion"]));
                    Cell(table).AlignRight().Text(Convert.ToString(r["cantidad"]));
                    Cell(table).AlignRight().Text(Fmt.N2(InvoiceData.D(r, "precio")));
                    Cell(table).AlignRight().Text(Fmt.N2(InvoiceData.D(r, "descuento")));
                    Cell(table).AlignRight().Text(Fmt.N2(InvoiceData.D(r, "itbis")));
                    Cell(table).AlignRight().Text(Fmt.N2(InvoiceData.D(r, "total")));
                }
            });

            col.Item().Row(row =>
            {
                row.RelativeItem().PaddingRight(20).Column(c =>
                {
                    if (x.Anulada && x.S("motivo_anulacion") != "")
                        c.Item().Text($"Motivo de anulación: {x.S("motivo_anulacion")}").FontColor(Colors.Red.Darken1);
                    c.Item().PaddingTop(4).Text($"Precios expresados en {AppSettings.Moneda}. Los productos exentos no generan ITBIS.")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(230).Column(c =>
                {
                    void Line(string label, decimal value, bool bold = false)
                    {
                        c.Item().PaddingVertical(2).Row(r =>
                        {
                            var a = r.RelativeItem().Text(label);
                            var b = r.ConstantItem(110).AlignRight().Text(Fmt.Money(value));
                            if (bold) { a.Bold().FontSize(12); b.Bold().FontSize(12); }
                        });
                    }
                    Line("Subtotal", x.D("subtotal"));
                    Line("Descuento", -x.D("descuento"));
                    Line($"ITBIS ({x.ItbisPct}%)", x.D("itbis"));
                    c.Item().LineHorizontal(1).LineColor(Azul);
                    Line("TOTAL", x.D("total"), true);
                    if (x.S("metodo_pago") == "Efectivo")
                    {
                        Line("Recibido", x.D("recibido"));
                        Line("Cambio", x.D("cambio"));
                    }
                });
            });
        });

        page.Footer().Column(f =>
        {
            f.Item().AlignCenter().Text(x.Co.Mensaje).FontSize(9).Italic();
            f.Item().AlignCenter().Text(t =>
            {
                t.Span("Página ").FontSize(8);
                t.CurrentPageNumber().FontSize(8);
                t.Span(" de ").FontSize(8);
                t.TotalPages().FontSize(8);
            });
        });
    }));

    static IContainer Cell(TableDescriptor t)
        => t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).PaddingHorizontal(4);

    // ---------------- Ticket térmico 80 mm ----------------
    static Document Ticket(InvoiceData x) => Document.Create(doc => doc.Page(page =>
    {
        page.ContinuousSize(80, Unit.Millimetre);
        page.Margin(4, Unit.Millimetre);
        page.DefaultTextStyle(t => t.FontSize(7.5f));

        page.Content().Column(c =>
        {
            c.Spacing(1.5f);
            if (x.Co.Logo != null) c.Item().AlignCenter().Height(36).Image(x.Co.Logo).FitArea();
            c.Item().AlignCenter().Text(x.Co.Nombre).FontSize(10).Bold();
            c.Item().AlignCenter().Text($"RNC: {x.Co.Rnc}");
            c.Item().AlignCenter().Text(x.Co.Direccion);
            c.Item().AlignCenter().Text($"Tel.: {x.Co.Telefono}");
            Dashed(c);
            c.Item().AlignCenter().Text(x.Titulo).Bold();
            if (x.Ncf != "")
            {
                c.Item().AlignCenter().Text($"NCF: {x.Ncf}").Bold();
                if (x.VenceNcf != "") c.Item().AlignCenter().Text($"Válido hasta: {x.VenceNcf}").FontSize(6.5f);
            }
            if (x.Anulada) c.Item().AlignCenter().Text("*** ANULADA ***").Bold();
            c.Item().Text($"Factura: {x.Numero}");
            c.Item().Text($"Fecha: {x.Fecha}");
            c.Item().Text($"Cajero: {x.S("cajero")}");
            c.Item().Text($"Cliente: {x.S("cliente")}");
            if (x.S("cli_doc") != "") c.Item().Text($"RNC/Cédula: {x.S("cli_doc")}");
            Dashed(c);
            foreach (DataRow r in x.Det.Rows)
            {
                c.Item().Text(Convert.ToString(r["descripcion"]));
                c.Item().Row(row =>
                {
                    row.RelativeItem().Text($"  {r["cantidad"]} x {Fmt.N2(InvoiceData.D(r, "precio"))}" +
                        (InvoiceData.D(r, "descuento") > 0 ? $"  desc. {Fmt.N2(InvoiceData.D(r, "descuento"))}" : ""));
                    row.ConstantItem(60).AlignRight().Text(Fmt.N2(InvoiceData.D(r, "total")));
                });
            }
            Dashed(c);
            void Line(string label, decimal value, bool bold = false)
            {
                c.Item().Row(r =>
                {
                    var a = r.RelativeItem().Text(label);
                    var b = r.ConstantItem(80).AlignRight().Text(Fmt.Money(value));
                    if (bold) { a.Bold().FontSize(10); b.Bold().FontSize(10); }
                });
            }
            Line("Subtotal", x.D("subtotal"));
            Line("Descuento", -x.D("descuento"));
            Line($"ITBIS ({x.ItbisPct}%)", x.D("itbis"));
            Line("TOTAL", x.D("total"), true);
            Line($"Pago: {x.S("metodo_pago")}", x.S("metodo_pago") == "Efectivo" ? x.D("recibido") : x.D("total"));
            if (x.S("metodo_pago") == "Efectivo") Line("Cambio", x.D("cambio"));
            Dashed(c);
            c.Item().AlignCenter().Text(x.Co.Mensaje).Italic().FontSize(7);
        });
    }));

    static void Dashed(ColumnDescriptor c) => c.Item().PaddingVertical(2).LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
}

public static class CashPdf
{
    /// <summary>Reporte de cierre (cuadre) de caja.</summary>
    public static string Generate(long cajaId, string outputDir = null)
    {
        var s = CashService.Summary(cajaId);
        var h = Db.Query("SELECT * FROM cajas WHERE id=@id", "@id", cajaId).Rows[0];
        var movs = Db.Query("SELECT fecha, tipo, monto, IFNULL(motivo,'') AS motivo FROM caja_movimientos WHERE caja_id=@c ORDER BY id", "@c", cajaId);
        var co = Company.Load();
        bool cerrada = (string)h["estado"] == "Cerrada";
        decimal contado = h["efectivo_contado"] is DBNull ? 0 : Convert.ToDecimal(h["efectivo_contado"]);
        decimal dif = h["diferencia"] is DBNull ? 0 : Convert.ToDecimal(h["diferencia"]);
        var path = Path.Combine(outputDir ?? AppPaths.Cierres, $"Caja_{cajaId:D5}.pdf");
        var azul = Colors.Blue.Darken3;

        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(40);
            page.DefaultTextStyle(t => t.FontSize(10));
            page.Header().Column(c =>
            {
                c.Item().Text(co.Nombre).FontSize(10).FontColor(Colors.Grey.Darken2);
                c.Item().Text(cerrada ? $"Cierre de caja #{cajaId}" : $"Corte parcial de caja #{cajaId}").FontSize(18).Bold().FontColor(azul);
                c.Item().Text($"Cajero: {s.Usuario}   ·   Apertura: {s.Apertura:dd/MM/yyyy hh:mm tt}" +
                              (cerrada ? $"   ·   Cierre: {DateTime.Parse((string)h["cierre"], CultureInfo.InvariantCulture):dd/MM/yyyy hh:mm tt}" : ""));
                c.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
            });
            page.Content().Column(c =>
            {
                c.Spacing(4);
                void Line(string label, decimal v, bool bold = false, QuestPDF.Infrastructure.Color? color = null)
                {
                    c.Item().Row(r =>
                    {
                        var a = r.RelativeItem().Text(label);
                        var b = r.ConstantItem(150).AlignRight().Text(Fmt.Money(v));
                        if (bold) { a.Bold(); b.Bold(); }
                        if (color.HasValue) b.FontColor(color.Value);
                    });
                }
                c.Item().Text("VENTAS").Bold().FontColor(azul);
                Line($"Facturas emitidas ({s.Facturas})", s.TotalVentas, true);
                Line("   Efectivo", s.VentasEfectivo);
                Line("   Tarjeta", s.VentasTarjeta);
                Line("   Transferencia", s.VentasTransferencia);
                Line("   ITBIS incluido", s.Itbis);
                if (s.Anuladas > 0) c.Item().Text($"   Ventas anuladas: {s.Anuladas}").FontColor(Colors.Red.Darken1);
                c.Item().PaddingTop(10).Text("EFECTIVO").Bold().FontColor(azul);
                Line("Fondo inicial", s.Fondo);
                Line("+ Ventas en efectivo", s.VentasEfectivo);
                Line("+ Ingresos de efectivo", s.Ingresos);
                Line("− Retiros de efectivo", s.Retiros);
                c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
                Line("Efectivo esperado en caja", s.EfectivoEsperado, true);
                if (cerrada)
                {
                    Line("Efectivo contado", contado, true);
                    Line(dif == 0 ? "Diferencia (cuadrada)" : dif > 0 ? "Sobrante" : "Faltante", dif, true,
                        dif == 0 ? Colors.Green.Darken2 : Colors.Red.Darken1);
                }
                if (movs.Rows.Count > 0)
                {
                    c.Item().PaddingTop(10).Text("MOVIMIENTOS DE EFECTIVO").Bold().FontColor(azul);
                    foreach (DataRow m in movs.Rows)
                        c.Item().Row(r =>
                        {
                            r.ConstantItem(120).Text(Convert.ToString(m["fecha"]));
                            r.ConstantItem(70).Text(Convert.ToString(m["tipo"]));
                            r.RelativeItem().Text(Convert.ToString(m["motivo"]));
                            r.ConstantItem(110).AlignRight().Text(Fmt.Money(Convert.ToDecimal(m["monto"])));
                        });
                }
                if (h["notas"] is string n && n.Trim() != "")
                    c.Item().PaddingTop(10).Text($"Notas: {n.Trim()}").Italic();
                c.Item().PaddingTop(50).Row(r =>
                {
                    r.RelativeItem().PaddingRight(30).Column(f => { f.Item().LineHorizontal(0.5f); f.Item().AlignCenter().Text("Firma del cajero").FontSize(8); });
                    r.RelativeItem().PaddingLeft(30).Column(f => { f.Item().LineHorizontal(0.5f); f.Item().AlignCenter().Text("Firma del supervisor").FontSize(8); });
                });
            });
            page.Footer().AlignRight().Text($"Generado: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8);
        })).GeneratePdf(path);
        return path;
    }
}

public static class ReportPdf
{
    /// <summary>Exporta cualquier tabla de reporte a PDF.</summary>
    public static void Generate(string title, string subtitle, DataTable dt, string path)
    {
        var cols = dt.Columns.Cast<DataColumn>().Where(c => c.ColumnName != "id" && !c.ColumnName.StartsWith("_")).ToList();
        bool landscape = cols.Count > 6;
        var azul = Colors.Blue.Darken3;
        var co = Company.Load();

        Document.Create(doc => doc.Page(page =>
        {
            page.Size(landscape ? PageSizes.Letter.Landscape() : PageSizes.Letter);
            page.Margin(30);
            page.DefaultTextStyle(x => x.FontSize(9));

            page.Header().Row(row =>
            {
                if (co.Logo != null) row.ConstantItem(50).PaddingRight(8).Height(40).Image(co.Logo).FitArea();
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(co.Nombre).FontSize(10).FontColor(Colors.Grey.Darken2);
                    c.Item().Text(title).FontSize(16).Bold().FontColor(azul);
                    c.Item().Text(subtitle).FontColor(Colors.Grey.Darken1);
                    c.Item().PaddingVertical(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
                });
            });

            page.Content().Table(table =>
            {
                table.ColumnsDefinition(cd => { foreach (var _ in cols) cd.RelativeColumn(); });
                table.Header(hd =>
                {
                    foreach (var col in cols)
                    {
                        var cell = hd.Cell().Background(azul).Padding(4);
                        (IsNumeric(col) ? cell.AlignRight() : cell).Text(col.ColumnName).FontColor(Colors.White).Bold();
                    }
                });
                foreach (DataRow r in dt.Rows)
                    foreach (var col in cols)
                    {
                        var cell = table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);
                        var val = r[col] is DBNull ? "" :
                            col.DataType == typeof(double) ? Fmt.N2(Convert.ToDecimal(r[col])) : Convert.ToString(r[col]);
                        (IsNumeric(col) ? cell.AlignRight() : cell).Text(val);
                    }
            });

            page.Footer().Row(r =>
            {
                r.RelativeItem().Text($"Generado: {DateTime.Now:dd/MM/yyyy HH:mm} por {Session.Nombre}").FontSize(8);
                r.RelativeItem().AlignRight().Text(t => { t.Span("Página ").FontSize(8); t.CurrentPageNumber().FontSize(8); });
            });
        })).GeneratePdf(path);
    }

    static bool IsNumeric(DataColumn c) => c.DataType == typeof(double) || c.DataType == typeof(long);
}
