namespace SmartProcessAI.Services;

public static class MuestrasReglas
{
    public static List<Compra> Compras()
    {
        return new List<Compra>
        {
            new() { Descripcion = "Laptop para el área de ventas", Monto = 1250m, ClasificacionRegistrada = "Gasto" },
            new() { Descripcion = "Papelería de oficina", Monto = 85.50m, ClasificacionRegistrada = "Gasto" },
            new() { Descripcion = "Estantería metálica para bodega", Monto = 2300m, ClasificacionRegistrada = "ActivoFijo" },
            new() { Descripcion = "Mercadería para reventa", Monto = 4200m, ClasificacionRegistrada = "Inventario" }
        };
    }

    public static List<VentaEmitida> Ventas()
    {
        return new List<VentaEmitida>
        {
            new() { Descripcion = "Venta a Distribuidora Ejemplo", TipoCliente = "ContribuyenteIVA", TipoDocumento = "Factura" },
            new() { Descripcion = "Venta a cliente de mostrador", TipoCliente = "ConsumidorFinal", TipoDocumento = "Factura" },
            new() { Descripcion = "Venta a Comercial Muestra", TipoCliente = "ContribuyenteIVA", TipoDocumento = "CreditoFiscal" },
            new() { Descripcion = "Venta a persona natural", TipoCliente = "ConsumidorFinal", TipoDocumento = "CreditoFiscal" }
        };
    }
}
