namespace SistemaVentas;

public class CartLine
{
    public long ProductoId { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public int Cantidad { get; set; }
    public decimal Precio { get; set; }
    public decimal Costo { get; set; }
    public decimal DescuentoPct { get; set; }
    public bool AplicaItbis { get; set; } = true;
    public int StockDisponible { get; set; }

    // Calculados por TaxCalculator
    public decimal Importe => Cantidad * Precio;
    public decimal DescuentoLinea { get; internal set; }
    public decimal DescuentoGeneral { get; internal set; }
    public decimal DescuentoTotal => DescuentoLinea + DescuentoGeneral;
    public decimal BaseImponible { get; internal set; }
    public decimal Itbis { get; internal set; }
    public decimal Total { get; internal set; }
}

public class SaleTotals
{
    public decimal Subtotal { get; set; }      // suma de cantidad × precio
    public decimal Descuento { get; set; }     // descuentos por línea + descuento general
    public decimal BaseGravada { get; set; }   // base sujeta a ITBIS
    public decimal BaseExenta { get; set; }    // base exenta
    public decimal Itbis { get; set; }
    public decimal Total { get; set; }
}

/// <summary>
/// Cálculo de impuestos y descuentos. Los precios de los productos NO incluyen ITBIS.
///  1. Importe = cantidad × precio
///  2. Descuento de línea = importe × % línea
///  3. Descuento general = (importe − desc. línea) × % general
///  4. Base imponible = importe − descuentos
///  5. ITBIS = base × tasa (solo si el producto está gravado)
///  6. Total línea = base + ITBIS
/// </summary>
public static class TaxCalculator
{
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static SaleTotals Calculate(IEnumerable<CartLine> lines, decimal descuentoGeneralPct, decimal itbisPct)
    {
        descuentoGeneralPct = Math.Clamp(descuentoGeneralPct, 0, 100);
        var t = new SaleTotals();
        foreach (var l in lines)
        {
            var pct = Math.Clamp(l.DescuentoPct, 0, 100);
            l.DescuentoLinea = Round(l.Importe * pct / 100m);
            var neto = l.Importe - l.DescuentoLinea;
            l.DescuentoGeneral = Round(neto * descuentoGeneralPct / 100m);
            l.BaseImponible = neto - l.DescuentoGeneral;
            l.Itbis = l.AplicaItbis ? Round(l.BaseImponible * itbisPct / 100m) : 0m;
            l.Total = l.BaseImponible + l.Itbis;

            t.Subtotal += l.Importe;
            t.Descuento += l.DescuentoTotal;
            if (l.AplicaItbis) t.BaseGravada += l.BaseImponible; else t.BaseExenta += l.BaseImponible;
            t.Itbis += l.Itbis;
            t.Total += l.Total;
        }
        return t;
    }
}
