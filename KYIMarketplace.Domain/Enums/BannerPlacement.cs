namespace KYIMarketplace.Domain.Enums;

/// <summary>Місце банера на сайті.</summary>
public enum BannerPlacement
{
    Hero = 0,        // слайдер угорі головної
    Promo = 1,       // бічний банер акції поруч зі слайдером
    Collection = 2,  // банер нової колекції
    Wide = 3,        // широкий банер посередині головної
    Search = 4       // блок серії серед результатів пошуку
}
