using System.Text.Encodings.Web;
using System.Text.Json;

namespace Restoran.Api.Features.SiteMenu;

/// <summary>Hostinge yüklenecek dosyalar: guncelle.php (menüyü alır, menu.json yazar) ve menu.js (sitenin menüsü menu.json'dan çizilir).</summary>
public static class SiteFiles
{
    public static string UpdatePhp(string secret) => $$"""
        <?php
        // Restoran programından gelen menüyü bu klasöre menu.json olarak kaydeder.
        // Anahtar programın Menü ve Masalar > QR menü > Web sitesindeki menü bölümündedir; orada yenilenirse bu dosya da yenilenmelidir.
        // Bu dosyayı kimseyle paylaşmayın.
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

    /// <summary>Sitesi olmayanlar için tek dosyalık menü sayfası: aynı klasördeki menu.json'u okur.</summary>
    public static string MenuPage(string? restaurantName)
    {
        var title = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(restaurantName) ? "Menü" : restaurantName);
        return $$"""
            <!doctype html>
            <html lang="tr">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{(title == "Menü" ? "Menü" : title + " · Menü")}}</title>
            <style>
              :root { --c: #0f766e; --bg: #f6f7f7; --card: #fff; --muted: #6b7280; --line: #e5e7eb; }
              * { box-sizing: border-box; }
              body { margin: 0; font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; background: var(--bg); color: #111827; }
              header { text-align: center; padding: 28px 16px 12px; }
              h1 { margin: 0; font-size: 1.6rem; }
              header p { margin: 4px 0 0; color: var(--muted); font-size: .9rem; }
              nav { position: sticky; top: 0; z-index: 2; display: flex; gap: 8px; overflow-x: auto; padding: 10px 16px; background: rgba(246,247,247,.95); border-bottom: 1px solid var(--line); scrollbar-width: none; }
              nav a { flex: 0 0 auto; padding: 6px 14px; border: 1px solid var(--line); border-radius: 999px; background: var(--card); color: inherit; text-decoration: none; font-size: .9rem; }
              main { max-width: 640px; margin: 0 auto; padding: 0 16px 40px; }
              section { scroll-margin-top: 64px; }
              h2 { margin: 24px 0 10px; font-size: 1.15rem; }
              ul { list-style: none; margin: 0; padding: 0; background: var(--card); border: 1px solid var(--line); border-radius: 14px; }
              li { display: flex; justify-content: space-between; gap: 12px; padding: 12px 14px; border-top: 1px solid var(--line); }
              li:first-child { border-top: 0; }
              .price { color: var(--c); font-weight: 600; white-space: nowrap; }
              .out { opacity: .5; }
              .out .price { color: #b91c1c; font-weight: 500; }
              .msg { text-align: center; color: var(--muted); padding: 40px 0; }
            </style>
            </head>
            <body>
            <header><h1>{{title}}</h1><p id="updated"></p></header>
            <nav id="nav"></nav>
            <main id="menu"><p class="msg">Menü yükleniyor…</p></main>
            <script>
            (function () {
              function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
              function price(n) { return Number(n).toLocaleString('tr-TR', { maximumFractionDigits: 2 }) + ' ₺'; }
              function render(data) {
                var nav = document.getElementById('nav'), menu = document.getElementById('menu');
                nav.textContent = ''; menu.textContent = '';
                data.categories.forEach(function (c, i) {
                  if (!c.items || !c.items.length) return;
                  var link = el('a', null, c.category); link.href = '#k' + i; nav.appendChild(link);
                  var section = el('section'); section.id = 'k' + i;
                  section.appendChild(el('h2', null, c.category));
                  var list = el('ul');
                  c.items.forEach(function (item) {
                    var row = el('li', item.available ? '' : 'out');
                    row.appendChild(el('span', null, item.name));
                    row.appendChild(el('span', 'price', item.available ? price(item.price) : 'Tükendi'));
                    list.appendChild(row);
                  });
                  section.appendChild(list); menu.appendChild(section);
                });
                if (data.updatedAt) document.getElementById('updated').textContent = 'Güncelleme: ' + new Date(data.updatedAt).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' });
              }
              function load() {
                fetch('menu.json?t=' + Date.now()).then(function (r) { if (!r.ok) throw r; return r.json(); }).then(render).catch(function () {
                  if (!document.querySelector('section')) document.getElementById('menu').innerHTML = '<p class="msg">Menü henüz yüklenmedi.</p>';
                });
              }
              load();
              setInterval(load, 5 * 60 * 1000);
            })();
            </script>
            </body>
            </html>

            """;
    }
}
