using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Printing;

/// <summary>Yazıcının ağ ayarları (ip_config.htm sayfasındaki alanlar).</summary>
public sealed record PrinterNetworkConfig(
    bool Dhcp,
    string Ip,
    string Mask,
    string Gateway,
    string? Mac = null);

/// <summary>
/// Xprinter ağ kartının web arayüzü üzerinden IP/DHCP ayarı.
/// Kartın sunucusu başlıksız (HTTP/0.9) cevap verdiği için standart HttpClient yerine
/// düz TCP ile istek atılır. Sayfalar: ip_info.htm (okuma), ip_config.htm?…&amp;save (yazma),
/// reset_prt.htm?reboot (yeniden başlatma; yeni ayar ancak bundan sonra geçerli olur).
/// </summary>
public static partial class XprinterNetwork
{
    public const int DefaultWebPort = 80;

    public static async Task<PrinterNetworkConfig> ReadAsync(string host, CancellationToken ct, int webPort = DefaultWebPort)
    {
        var page = await GetAsync(host, webPort, "/ip_config.htm", ct);
        var config = ParseConfigPage(page)
            ?? throw new DomainException($"{host} adresindeki cihazın ağ ayarları okunamadı. Bu özellik Xprinter ağ kartları içindir.");
        if (config.Mac is null)
        {
            try
            {
                config = config with { Mac = ParseMac(await GetAsync(host, webPort, "/ip_info.htm", ct)) };
            }
            catch (DomainException)
            {
                // MAC yalnızca bilgi amaçlı; okunamazsa ayar yine gösterilir.
            }
        }
        return config;
    }

    /// <summary>Ayarı kaydeder ve yazıcıyı yeniden başlatır.</summary>
    public static async Task ApplyAsync(string host, PrinterNetworkConfig config, CancellationToken ct, int webPort = DefaultWebPort)
    {
        Validate(config);
        await GetAsync(host, webPort, "/ip_config.htm?" + BuildSaveQuery(config), ct);
        try
        {
            await GetAsync(host, webPort, "/reset_prt.htm?reboot=Restart", ct);
        }
        catch (DomainException)
        {
            // Yazıcı yeniden başlarken bağlantıyı cevap vermeden kapatabilir; bu beklenen bir durum.
        }
    }

    /// <summary>Xprinter'ın kendi sayfasındaki kurallar + aynı ağda olma şartı.</summary>
    public static void Validate(PrinterNetworkConfig c)
    {
        if (c.Dhcp)
            return;
        if (!TryParse(c.Ip, out var ip) || !TryParse(c.Mask, out var mask) || !TryParse(c.Gateway, out var gateway))
            throw new DomainException("IP adresi, alt ağ maskesi ve ağ geçidi 192.168.1.50 biçiminde olmalı.");

        var b = ip.GetAddressBytes();
        if (b[0] is 0 or 127 or > 223)
            throw new DomainException("IP adresinin ilk bölümü 1–223 arasında olmalı (127 olamaz).");
        if (b[3] is 0 or 255)
            throw new DomainException("IP adresinin son bölümü 0 veya 255 olamaz.");
        if (!IsValidMask(mask))
            throw new DomainException("Alt ağ maskesi geçersiz (genelde 255.255.255.0).");

        var m = Subnet.ToUInt(mask);
        if ((Subnet.ToUInt(ip) & m) != (Subnet.ToUInt(gateway) & m))
            throw new DomainException("IP adresi ile ağ geçidi aynı ağda değil. Yazıcı bu ayarla ulaşılamaz hale gelir.");
    }

    public static string BuildSaveQuery(PrinterNetworkConfig c)
    {
        var parts = new List<string> { $"dhcp_mode={(c.Dhcp ? 1 : 0)}" };
        if (c.Dhcp)
            parts.Add("DHCP_time=90");
        else
        {
            Add("IP", c.Ip);
            Add("MASK", c.Mask);
            Add("GW_IP", c.Gateway);
        }
        parts.Add("__use_dhcp=" + (c.Dhcp ? 1 : 0));
        parts.Add("save=+Save+");
        return string.Join('&', parts);

        void Add(string name, string address)
        {
            var octets = address.Trim().Split('.');
            for (var i = 0; i < 4; i++)
                parts.Add($"{name}_{i + 1}={int.Parse(octets[i])}");
        }
    }

    /// <summary>ip_config.htm sayfasını okur. Sayfa beklenen alanları içermiyorsa null döner.</summary>
    public static PrinterNetworkConfig? ParseConfigPage(string html)
    {
        var values = InputRegex().Matches(html)
            .Select(m => (Name: Attribute(m.Value, "name"), Value: Attribute(m.Value, "value"), Tag: m.Value))
            .ToList();

        string? Address(string prefix)
        {
            var octets = Enumerable.Range(1, 4)
                .Select(i => values.FirstOrDefault(v => v.Name.Equals($"{prefix}_{i}", StringComparison.OrdinalIgnoreCase)).Value)
                .ToArray();
            return octets.All(o => int.TryParse(o, out var n) && n is >= 0 and <= 255) ? string.Join('.', octets.Select(int.Parse)) : null;
        }

        var ip = Address("IP");
        var mask = Address("MASK");
        var gateway = Address("GW_IP");
        if (ip is null || mask is null || gateway is null)
            return null;

        var dhcp = values.Any(v => v.Name.Equals("dhcp_mode", StringComparison.OrdinalIgnoreCase)
                                   && v.Value == "1"
                                   && v.Tag.Contains("CHECKED", StringComparison.OrdinalIgnoreCase));
        return new PrinterNetworkConfig(dhcp, ip, mask, gateway, ParseMac(html));
    }

    private static string Attribute(string tag, string name) =>
        AttributeRegex().Matches(tag).FirstOrDefault(m => m.Groups["key"].Value.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Groups["val"].Value ?? "";

    private static string? ParseMac(string html) =>
        MacRegex().Match(html) is { Success: true } m ? m.Value.Replace('-', ':').ToUpperInvariant() : null;

    private static bool TryParse(string? text, out IPAddress address)
    {
        address = IPAddress.None;
        return text is not null
               && text.Trim().Split('.').Length == 4
               && IPAddress.TryParse(text.Trim(), out address!)
               && address.AddressFamily == AddressFamily.InterNetwork;
    }

    private static bool IsValidMask(IPAddress mask)
    {
        var m = Subnet.ToUInt(mask);
        return m >> 24 == 255 && (~m & (~m + 1)) == 0 && m != uint.MaxValue;
    }

    /// <summary>Başlıksız (HTTP/0.9) cevapları da kabul eden basit GET.</summary>
    private static async Task<string> GetAsync(string host, int port, string path, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            await using var stream = client.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"GET {path} HTTP/1.0\r\nHost: {host}\r\nConnection: close\r\n\r\n"), timeout.Token);

            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            try
            {
                int read;
                while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
                    buffer.Write(chunk, 0, read);
            }
            catch (IOException) when (buffer.Length > 0)
            {
                // Bu kartlar sayfayı gönderdikten sonra bağlantıyı sert kapatabiliyor.
            }

            var text = Encoding.Latin1.GetString(buffer.ToArray());
            if (text.Length == 0)
                throw new IOException("Boş cevap");
            return text;
        }
        catch (Exception e) when (e is SocketException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new DomainException($"{host} yazıcısının ayar sayfasına bağlanılamadı.");
        }
    }

    [GeneratedRegex("""<input\b[^>]*>""", RegexOptions.IgnoreCase)]
    private static partial Regex InputRegex();

    [GeneratedRegex("""\b(?<key>[\w-]+)\s*=\s*(?:"(?<val>[^"]*)"|'(?<val>[^']*)'|(?<val>[^\s>]+))""")]
    private static partial Regex AttributeRegex();

    [GeneratedRegex("""\b[0-9A-Fa-f]{2}(?:[-:][0-9A-Fa-f]{2}){5}\b""")]
    private static partial Regex MacRegex();
}
