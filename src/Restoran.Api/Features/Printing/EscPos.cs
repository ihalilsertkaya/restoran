using System.Text;

namespace Restoran.Api.Features.Printing;

/// <summary>
/// Termal fiş yazıcıları için ESC/POS komutları. Türkçe karakterler PC857 kod sayfasıyla basılır.
/// Width: bir satıra sığan karakter sayısı (80 mm kağıtta 48, 58 mm kağıtta 32).
/// </summary>
public sealed class EscPos(int width)
{
    private static readonly Encoding Turkish;
    // Başlat (ESC @), Çince/Kanji modunu kapat (FS .), kod sayfası 13 = PC857 (ESC t 13).
    // Xprinter gibi Çin pazarı yazıcılar Çince modda açılır; FS . gönderilmezse Türkçe harfler
    // iki baytlık Çince karakter olarak basılır.
    private readonly List<byte> _bytes = [0x1B, 0x40, 0x1C, 0x2E, 0x1B, 0x74, 13];

    static EscPos()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Turkish = Encoding.GetEncoding(857);
    }

    public int Width { get; } = width;

    public EscPos Left() => Add(0x1B, 0x61, 0);
    public EscPos Center() => Add(0x1B, 0x61, 1);
    public EscPos Bold(bool on = true) => Add(0x1B, 0x45, on ? (byte)1 : (byte)0);

    /// <summary>Çift yükseklik: satır genişliği değişmez, okunması kolaylaşır (mutfak fişi).</summary>
    public EscPos Tall(bool on = true) => Add(0x1D, 0x21, on ? (byte)0x01 : (byte)0);

    /// <summary>Çift en ve yükseklik: başlıklar için; satıra yarısı kadar karakter sığar.</summary>
    public EscPos Big(bool on = true) => Add(0x1D, 0x21, on ? (byte)0x11 : (byte)0);

    /// <summary>Küçük yazı tipi (Font B): satıra daha çok karakter sığar, göze batmaz.</summary>
    public EscPos Small(bool on = true) => Add(0x1B, 0x4D, on ? (byte)1 : (byte)0);

    /// <summary>Beyaz üstüne siyah (ters) yazı: İPTAL satırları göze çarpsın.</summary>
    public EscPos Inverted(bool on = true) => Add(0x1D, 0x42, on ? (byte)1 : (byte)0);

    public EscPos Line(string text = "")
    {
        _bytes.AddRange(Turkish.GetBytes(Printable(text)));
        return Add(0x0A);
    }

    /// <summary>Uzun metni kelime sınırından bölerek birden çok satıra yazar.</summary>
    public EscPos Wrapped(string text, string indent = "", int? width = null)
    {
        foreach (var line in Wrap(text, (width ?? Width) - indent.Length))
            Line(indent + line);
        return this;
    }

    /// <summary>Sola dayalı metin + sağa dayalı tutar; sığmazsa metin alt satıra kayar.</summary>
    public EscPos Columns(string left, string right, int? width = null)
    {
        var w = width ?? Width;
        if (left.Length + right.Length + 1 > w)
        {
            Wrapped(left, width: w);
            return Line(right.PadLeft(w));
        }
        return Line(left + right.PadLeft(w - left.Length));
    }

    public EscPos Separator(char c = '-') => Line(new string(c, Width));
    public EscPos Feed(int lines) => Add(0x1B, 0x64, (byte)lines);
    public EscPos Cut() => Feed(4).Add(0x1D, 0x56, 0x00);

    public byte[] ToArray() => [.. _bytes];

    private EscPos Add(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Kod sayfasında olmayan karakterleri okunur karşılıklarıyla değiştirir.</summary>
    private static string Printable(string text) => text
        .Replace("₺", "TL")
        .Replace("·", "-")
        .Replace("“", "\"")
        .Replace("”", "\"")
        .Replace("−", "-");

    private static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new StringBuilder();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                yield return line.ToString();
                line.Clear();
            }
            // Tek kelime satırdan uzunsa zorla bölünür.
            var rest = word;
            while (rest.Length > width)
            {
                yield return rest[..width];
                rest = rest[width..];
            }
            if (line.Length > 0)
                line.Append(' ');
            line.Append(rest);
        }
        if (line.Length > 0)
            yield return line.ToString();
    }
}
