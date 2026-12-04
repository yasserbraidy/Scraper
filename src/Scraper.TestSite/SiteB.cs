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
        <title>Demo Jobs Reader</title>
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
          function money(v) { return '$' + Math.round(Number(v)).toString().replace(/\B(?=(\d{3})+(?!\d))/g, ','); }
          function frame(title, main) {
            document.title = title + ' | Demo Jobs Reader';
            return '<div class="cookie-banner" role="dialog">We use cookies. <button type="button">Accept</button></div>' +
              '<div class="ad" data-ad="banner"><p>Sponsored: recruiting tools on sale</p></div>' +
              '<header><nav class="site-nav"><a href="/b/">Home</a> <a href="/b/jobs?page=1">All jobs</a></nav></header>' +
              '<main class="rendered" data-ready="1">' + main + '</main>' +
              '<footer><p>Demo Jobs Reader test site.</p><p><a href="/b/secret/">Staff area</a> | <a href="/private/notes">Internal notes</a></p></footer>';
          }
          function renderList(d) {
            var rows = d.items.map(function (b) {
              return '<li><a href="/b/job/' + esc(b.slug) + '">' + esc(b.title) + '</a> at ' + esc(b.company) +
                ' <span class="list-salary">' + money(b.salary) + '</span></li>';
            }).join('');
            var pager = '';
            if (d.page > 1) pager += '<a rel="prev" href="/b/jobs?page=' + (d.page - 1) + '">Previous</a> ';
            for (var p = 1; p <= d.pages; p++) {
              pager += p === d.page ? '<span class="current">' + p + '</span> ' : '<a href="/b/jobs?page=' + p + '">' + p + '</a> ';
            }
            if (d.page < d.pages) pager += '<a rel="next" href="/b/jobs?page=' + (d.page + 1) + '">Next</a>';
            return frame('Jobs, page ' + d.page,
              '<h1>All jobs, page ' + d.page + ' of ' + d.pages + '</h1>' +
              '<p>' + d.total + ' jobs.</p><ul class="job-list">' + rows + '</ul>' +
              '<nav class="pagination" aria-label="Pagination">' + pager + '</nav>');
          }
          function renderJob(b) {
            var specs = [['Reference', 'reference', b.reference], ['Openings', 'openings', b.openings], ['Location', 'location', b.location], ['Job type', 'jobType', b.jobType]]
              .map(function (r) { return '<tr><th scope="row">' + r[0] + '</th><td data-field="' + r[1] + '">' + esc(r[2]) + '</td></tr>'; }).join('');
            return frame(b.title,
              '<article class="job"><h1 class="job-title">' + esc(b.title) + '</h1>' +
              '<p class="byline">at <span class="company" data-field="company">' + esc(b.company) + '</span> in <span data-field="category">' + esc(b.category) + '</span></p>' +
              '<p>Salary: <span class="salary">' + money(b.salary) + '</span> per year</p>' +
              '<p>Company rating: <span data-field="rating">' + Number(b.rating).toFixed(1) + '</span> / 5</p>' +
              '<h2>Description</h2>' + b.description.map(function (p) { return '<p>' + esc(p) + '</p>'; }).join('') +
              '<h2>Job details</h2><table class="specs"><thead><tr><th>Attribute</th><th>Value</th></tr></thead><tbody>' + specs + '</tbody></table>' +
              '<h2>Skills</h2><ul class="skills">' + b.skills.map(function (t) { return '<li>' + esc(t) + '</li>'; }).join('') + '</ul>' +
              '<h2>Related jobs</h2><ul class="related">' + b.related.map(function (r) {
                return '<li><a href="/b/job/' + esc(r.slug) + '">' + esc(r.title) + '</a></li>'; }).join('') + '</ul>' +
              '<p><a href="/b/jobs?page=1">Back to all jobs</a></p></article>');
          }
          function notFound() { return frame('Not found', '<h1>Not found</h1><p>This job does not exist.</p>'); }
          function get(url) {
            return fetch(url).then(function (r) { return r.ok ? r.json() : null; });
          }
          var path = location.pathname.replace(/\/+$/, '');
          var m = path.match(/^\/b\/job\/([^\/]+)$/);
          var job;
          if (m) {
            job = get('/b/api/job/' + encodeURIComponent(m[1])).then(function (b) { return b ? renderJob(b) : notFound(); });
          } else {
            var page = new URLSearchParams(location.search).get('page') || '1';
            job = get('/b/api/jobs?page=' + encodeURIComponent(page)).then(function (d) { return d ? renderList(d) : notFound(); });
          }
          job.then(function (html) { app.innerHTML = html; });
        })();
        """;
}
