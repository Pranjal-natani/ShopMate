namespace ShopMate.Business.Enums;

/// <summary>
/// Unit a product is sold in. Product.SellingPrice is the price per one unit.
/// Piece and Packet quantities must be whole numbers.
/// </summary>
public enum MeasurementUnit
{
    Kg,
    Gram,
    Litre,
    Piece,
    Packet
}
