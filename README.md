# Sistema de Ventas y Facturación · v2.0

Aplicación de escritorio para Windows hecha en **C# (.NET 10, Windows Forms)**, con base de datos **SQLite** y documentos **PDF** (QuestPDF). Está pensada para comercios de República Dominicana: calcula el **ITBIS** y emite comprobantes fiscales **NCF**.

## Cómo ejecutar

Requisito: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run
```

Para generar la versión que se copia a otra PC:

```powershell
dotnet publish -c Release -o publicar
```

Los datos se guardan en `Documentos\SistemaVentas\`: la base de datos, las facturas, los cierres de caja, los reportes, los respaldos y el logo.

| Usuario | Contraseña inicial | Rol |
|---|---|---|
| `admin` | `admin123` | Administrador (acceso total) |
| `cajero` | `cajero123` | Cajero (dashboard, ventas, caja, su historial, clientes) |

En el primer inicio de sesión el sistema **obliga a cambiar** la contraseña. La nueva debe tener 6 caracteres o más y combinar letras y números.

## Funciones

**Interfaz**
- Tema **claro y oscuro**, que se cambia con el botón ☾/☀ de la barra lateral o del inicio de sesión. Cada usuario conserva el suyo.
- Menú lateral con íconos, ventanas de mensaje y notificaciones propias, y pestañas y tablas con el estilo del tema.
- Atajos de teclado: **F2** venta · **F3** buscar producto · **F4** cliente · **Supr** quitar línea · **F12** cobrar.
- Antes de salir, cambiar de módulo o cambiar de tema, avisa si hay una venta o una compra sin terminar.

**Ventas y caja**
- Punto de venta con búsqueda por código de barras o por nombre, descuento por línea y descuento general, ITBIS, efectivo/tarjeta/transferencia y cambio.
- **Caja:** apertura con fondo inicial, ingresos y retiros de efectivo, y cierre con conteo físico. El sistema calcula el sobrante o el faltante e imprime el reporte de cierre con espacio para firmas. Si no hay una caja abierta, no se puede cobrar (se puede desactivar).
- **Comprobantes fiscales (NCF):** B01 Crédito Fiscal, B02 Consumo, B14 y B15. Cada tipo tiene su secuencia autorizada, su fecha de vencimiento y aviso cuando quedan pocos. B01, B14 y B15 exigen un cliente con RNC (9 dígitos) o cédula (11 dígitos).
- **Factura en PDF** tamaño carta o **ticket de 80 mm** para impresoras térmicas, con el logo de la empresa.
- Historial con búsqueda por factura, NCF, cliente o RNC. Permite reimprimir y anular (con motivo; el stock vuelve al inventario).

**Inventario y compras**
- Productos y categorías; productos gravados o exentos.
- Compras a proveedores, que actualizan el stock y el costo.
- Existencias con alertas, ajustes con motivo y kardex de movimientos.

**Administración**
- Usuarios y **roles con 18 permisos** configurables.
- **Bitácora de auditoría:** inicios de sesión, intentos fallidos, ventas, anulaciones, cajas, ajustes, cambios de usuarios y permisos, configuración y exportaciones.
- **13 reportes**, entre ellos el de **ventas con NCF en formato 607 (DGII)** y el de cierres de caja. Se exportan a Excel (CSV) y PDF.
- **Respaldo automático diario** (conserva los últimos N) y respaldo manual.
- Configuración de la empresa, el logo, la tasa de ITBIS, el formato de factura y las secuencias NCF.

**Seguridad:** las contraseñas se guardan con PBKDF2-SHA256 y salt. Tras 5 intentos fallidos el acceso se bloquea 30 segundos. Las ventas, compras, anulaciones, cajas y ajustes se guardan en **transacciones**: si algo falla, no queda nada a medias, ni siquiera un NCF consumido.

## Cálculo de ITBIS

Los precios se registran **sin ITBIS**. Para cada línea (`Services/TaxCalculator.cs`):

1. Importe = cantidad × precio
2. − descuento de línea (%) − descuento general (%)
3. ITBIS = base × 18 %, solo si el producto es gravado
4. Total = base + ITBIS

## Estructura

```
Core/       Sesión, permisos, contraseñas, auditoría, configuración y PDFs
Data/       Acceso a SQLite, esquema, migraciones y respaldos
Services/   Reglas de negocio: ventas, NCF, caja y cálculo de impuestos
UI/         Tema, componentes, login, ventana principal y catálogos genéricos
Views/      Pantallas de cada módulo
Tests/      Prueba automática de extremo a extremo
```

Las bases de datos de la versión 1 se actualizan solas al abrir esta versión (migraciones), sin perder datos.

## Prueba automática

```powershell
dotnet build
dotnet .\bin\Debug\net10.0-windows\win-x64\SistemaVentas.dll --selftest C:\temp\prueba
```

La prueba cubre 93 casos: seguridad, roles, impuestos, caja, NCF (validación de RNC, vencimiento, agotamiento y que no se consuma un NCF si la venta falla), anulaciones, auditoría, PDFs, los 13 reportes y todas las pantallas en tema claro y oscuro. Además deja capturas de cada pantalla.

> **Nota sobre Smart App Control:** si Windows bloquea el programa ("Una directiva de Control de aplicaciones bloqueó este archivo"), ejecútelo con `dotnet SistemaVentas.dll` o firme el ejecutable con un certificado de firma de código.
