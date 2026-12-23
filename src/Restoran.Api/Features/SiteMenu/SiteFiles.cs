using System.Text.Json;

namespace Restoran.Api.Features.SiteMenu;

/// <summary>Hostinge yüklenecek dosyalar: guncelle.php (menüyü alır, menu.json yazar) ve menu.js (sitenin menüsü menu.json'dan çizilir).</summary>
public static class SiteFiles
{
    public static string UpdatePhp(string secret) => $$"""
        <?php
        // Restoran programından gelen menüyü bu klasöre menu.json olarak kaydeder.
        // Anahtar programın Ayarlar > Site menüsü bölümünde oluşturuldu. Bu dosyayı kimseyle paylaşmayın.
        const MENU_KEY = '{{secret}}';

        header('Content-Type: application/json; charset=utf-8');
        header('Cache-Control: no-store');

        function reply($code, $body) { http_response_code($code); echo json_encode($body, JSON_UNESCAPED_UNICODE); exit; }

        if ($_SERVER['REQUEST_METHOD'] !== 'POST') reply(405, ['ok' => false, 'error' => 'POST gerekli']);
        $key = isset($_SERVER['HTTP_X_MENU_KEY']) ? $_SERVER['HTTP_X_MENU_KEY'] : '';
        if (!hash_equals(MENU_KEY, $key)) reply(403, ['ok' => false, 'error' => 'Anahtar hatalı']);

        $raw = file_get_contents('php://input', false, null, 0, 2097152);
        $data = json_decode($raw, true);
        if (!is_array($data) || !isset($data['categories']) || !is_array($data['categories'])) reply(400, ['ok' => false, 'error' => 'Geçersiz menü']);

        $target = __DIR__ . '/menu.json';
        $tmp = $target . '.tmp';
        if (file_put_contents($tmp, json_encode($data, JSON_UNESCAPED_UNICODE)) === false || !rename($tmp, $target))
            reply(500, ['ok' => false, 'error' => 'menu.json yazılamadı (klasör yazma izni?)']);
        reply(200, ['ok' => true]);

        """;

    /// <summary>Sitenin eski menu.js'i ile aynı "menuData" listesini üretir; menu.json okunamazsa indirildiği andaki menü yedek olarak gösterilir.</summary>
    public static string MenuJs(SiteMenuPayload fallback) => $$"""
        // Menü restoran programından gelir (menu.json, program her değişiklikte günceller).
        // menu.json okunamazsa aşağıdaki yedek liste gösterilir (bu dosyanın indirildiği andaki menü).
        var menuData = (function () {
          var fallback = {{JsonSerializer.Serialize(fallback, SiteMenuData.Json)}};
          var base = (document.currentScript && document.currentScript.src) || location.href;

          function esc(s) {
            return String(s).replace(/[&<>"']/g, function (c) {
              return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
            });
          }
          function price(n) {
            return Number(n).toLocaleString('tr-TR', { maximumFractionDigits: 2 }) + ' ₺';
          }
          function tabId(name, used) {
            var n = String(name).toLocaleLowerCase('tr');
            var id = n.indexOf('kebap') >= 0 ? 'tab-kebaplar'
              : n.indexOf('pide') >= 0 || n.indexOf('lahmacun') >= 0 ? 'tab-pide'
              : n.indexOf('çorba') >= 0 ? 'tab-corba'
              : n.indexOf('tatlı') >= 0 ? 'tab-tatli'
              : n.indexOf('içecek') >= 0 ? 'tab-icecek'
              : n.indexOf('kahve') >= 0 || n.indexOf('çay') >= 0 ? 'tab-kahve'
              : 'tab-' + (n.replace(/ı/g, 'i').normalize('NFD').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'diger');
            var unique = id, i = 2;
            while (used[unique]) unique = id + '-' + i++;
            used[unique] = true;
            return unique;
          }
          function convert(data) {
            var used = {};
            return data.categories.filter(function (c) { return c.items && c.items.length; }).map(function (c) {
              return {
                category: c.category,
                id: tabId(c.category, used),
                items: c.items.map(function (item) {
                  return { name: esc(item.name), price: item.available ? price(item.price) : '<small>Tükendi</small>' };
                })
              };
            });
          }

          try {
            var xhr = new XMLHttpRequest();
            xhr.open('GET', new URL('menu.json', base).href + '?t=' + Date.now(), false);
            xhr.send();
            if (xhr.status === 200) {
              var data = JSON.parse(xhr.responseText);
              if (data && data.categories && data.categories.length) return convert(data);
            }
          } catch (e) {
            // menu.json yoksa ya da bozuksa yedek liste kullanılır.
          }
          return convert(fallback);
        })();

        """;
}
