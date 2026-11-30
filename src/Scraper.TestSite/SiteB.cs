namespace Scraper.TestSite;

/// <summary>Site B: an empty HTML shell plus a script that fetches JSON and builds the whole DOM (including all links).</summary>
public static class SiteB
{
    public const int PageSize = 15;

    public const string Shell = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>BookHaven Reader</title>
        <meta name="viewport" content="width=device-width, initial-scale=1">
        </head>
        <body>
        <div id="app"></div>
        <script src="/b/app.js"></script>
        </body>
        </html>
        """;

    // Renderers return HTML strings so the very same code can be run outside a browser to produce fixtures.
    public const string Script = """
        (function () {
          var app = document.getElementById('app');
          function esc(s) {
            return String(s).replace(/[&<>"']/g, function (c) {
              return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
            });
          }
          function money(v) { return '$' + Number(v).toFixed(2); }
          function frame(title, main) {
            document.title = title + ' | BookHaven Reader';
            return '<div class="cookie-banner" role="dialog">We use cookies. <button type="button">Accept</button></div>' +
              '<div class="ad" data-ad="banner"><p>Sponsored: reading lamps on sale</p></div>' +
              '<header><nav class="site-nav"><a href="/b/">Home</a> <a href="/b/books?page=1">All books</a></nav></header>' +
              '<main class="rendered" data-ready="1">' + main + '</main>' +
              '<footer><p>BookHaven Reader test site.</p><p><a href="/b/secret/">Staff area</a> | <a href="/private/notes">Internal notes</a></p></footer>';
          }
          function renderList(d) {
            var rows = d.items.map(function (b) {
              return '<li><a href="/b/book/' + esc(b.slug) + '">' + esc(b.title) + '</a> by ' + esc(b.author) +
                ' <span class="list-price">' + money(b.price) + '</span></li>';
            }).join('');
            var pager = '';
            if (d.page > 1) pager += '<a rel="prev" href="/b/books?page=' + (d.page - 1) + '">Previous</a> ';
            for (var p = 1; p <= d.pages; p++) {
              pager += p === d.page ? '<span class="current">' + p + '</span> ' : '<a href="/b/books?page=' + p + '">' + p + '</a> ';
            }
            if (d.page < d.pages) pager += '<a rel="next" href="/b/books?page=' + (d.page + 1) + '">Next</a>';
            return frame('Books, page ' + d.page,
              '<h1>All books, page ' + d.page + ' of ' + d.pages + '</h1>' +
              '<p>' + d.total + ' titles.</p><ul class="book-list">' + rows + '</ul>' +
              '<nav class="pagination" aria-label="Pagination">' + pager + '</nav>');
          }
          function renderBook(b) {
            var specs = [['ISBN', 'isbn', b.isbn], ['Pages', 'pages', b.pages], ['Publisher', 'publisher', b.publisher], ['Format', 'format', b.format]]
              .map(function (r) { return '<tr><th scope="row">' + r[0] + '</th><td data-field="' + r[1] + '">' + esc(r[2]) + '</td></tr>'; }).join('');
            return frame(b.title,
              '<article class="book"><h1 class="book-title">' + esc(b.title) + '</h1>' +
              '<p class="byline">by <span class="author" data-field="author">' + esc(b.author) + '</span> in <span data-field="genre">' + esc(b.genre) + '</span></p>' +
              '<p>Price: <span class="price">' + money(b.price) + '</span></p>' +
              '<p>Rating: <span data-field="rating">' + Number(b.rating).toFixed(1) + '</span> / 5</p>' +
              '<h2>Description</h2>' + b.description.map(function (p) { return '<p>' + esc(p) + '</p>'; }).join('') +
              '<h2>Specifications</h2><table class="specs"><thead><tr><th>Attribute</th><th>Value</th></tr></thead><tbody>' + specs + '</tbody></table>' +
              '<h2>Themes</h2><ul class="themes">' + b.themes.map(function (t) { return '<li>' + esc(t) + '</li>'; }).join('') + '</ul>' +
              '<h2>Related books</h2><ul class="related">' + b.related.map(function (r) {
                return '<li><a href="/b/book/' + esc(r.slug) + '">' + esc(r.title) + '</a></li>'; }).join('') + '</ul>' +
              '<p><a href="/b/books?page=1">Back to all books</a></p></article>');
          }
          function notFound() { return frame('Not found', '<h1>Not found</h1><p>This book does not exist.</p>'); }
          function get(url) {
            return fetch(url).then(function (r) { return r.ok ? r.json() : null; });
          }
          var path = location.pathname.replace(/\/+$/, '');
          var m = path.match(/^\/b\/book\/([^\/]+)$/);
          var job;
          if (m) {
            job = get('/b/api/book/' + encodeURIComponent(m[1])).then(function (b) { return b ? renderBook(b) : notFound(); });
          } else {
            var page = new URLSearchParams(location.search).get('page') || '1';
            job = get('/b/api/books?page=' + encodeURIComponent(page)).then(function (d) { return d ? renderList(d) : notFound(); });
          }
          job.then(function (html) { app.innerHTML = html; });
        })();
        """;
}
