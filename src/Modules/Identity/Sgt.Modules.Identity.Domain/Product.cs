namespace Sgt.Modules.Identity.Domain;

/// <summary>Lisansla açılan ürünler. Core her zaman açıktır.</summary>
public enum Product
{
    Core,
    SPlus,
    SSlot,
    SVista,

    /// <summary>Casino asistanı: S Plus'a bağlı isteğe bağlı modül; S Plus lisansı olmadan açılmaz.</summary>
    Assistant,
}
