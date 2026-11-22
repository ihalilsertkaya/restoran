namespace Restoran.Api.Domain;

public class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public List<Product> Products { get; set; } = [];
}

public class Product
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public bool IsAvailable { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>data/images altındaki görsel dosyasının adı.</summary>
    public string? ImageFile { get; set; }

    /// <summary>Porsiyon, ekstra malzeme, pişirme gibi seçenek grupları (boş olabilir).</summary>
    public List<OptionGroup> OptionGroups { get; set; } = [];

    /// <summary>
    /// Seçilen seçenek kimliklerini doğrular (başka ürünün seçeneği olamaz, zorunlu grup boş bırakılamaz,
    /// tekli grupta en fazla bir seçim) ve gruba göre sıralı döndürür.
    /// </summary>
    public IReadOnlyList<ChosenOption> ChooseOptions(IEnumerable<int> optionIds)
    {
        var ids = optionIds.Distinct().ToList();
        var known = OptionGroups.SelectMany(g => g.Options.Select(o => (Group: g, Option: o))).ToList();
        if (ids.Any(id => known.All(k => k.Option.Id != id)))
            throw new DomainException($"{Name} için geçersiz seçenek seçildi.");

        var chosen = new List<ChosenOption>();
        foreach (var group in OptionGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Id))
        {
            var picked = group.Options.Where(o => ids.Contains(o.Id)).OrderBy(o => o.SortOrder).ThenBy(o => o.Id).ToList();
            if (group.IsRequired && picked.Count == 0)
                throw new DomainException($"{Name}: '{group.Name}' seçilmeli.");
            if (!group.AllowMultiple && picked.Count > 1)
                throw new DomainException($"{Name}: '{group.Name}' için en fazla bir seçenek seçilebilir.");
            chosen.AddRange(picked.Select(o => new ChosenOption(o.Name, o.PriceDelta)));
        }
        return chosen;
    }
}

/// <summary>Ürünün bir seçenek grubu: ör. "Porsiyon" (zorunlu, tek seçim) veya "Ekstra" (isteğe bağlı, çoklu).</summary>
public class OptionGroup
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public required string Name { get; set; }
    public bool IsRequired { get; set; }
    public bool AllowMultiple { get; set; }
    public int SortOrder { get; set; }
    public List<ProductOption> Options { get; set; } = [];
}

/// <summary>Gruptaki bir seçenek. PriceDelta ürün fiyatına eklenir (eksi olabilir: yarım porsiyon).</summary>
public class ProductOption
{
    public int Id { get; set; }
    public int OptionGroupId { get; set; }
    public required string Name { get; set; }
    public decimal PriceDelta { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Siparişe yazılan seçim: ad ve fiyat farkı o anki haliyle kopyalanır.</summary>
public record ChosenOption(string Name, decimal PriceDelta);
