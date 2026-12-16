// Builds ONE PDF: the Phase 1 report (docs/report/report.html) followed by the Phase 2 report (report/report.md), with tables and
// Mermaid diagrams rendered, through headless Microsoft Edge or Chrome.
//
//   node scripts/build-final-report.mjs [output.pdf]        default output: docs/report/report.pdf
//
// Needs Edge or Chrome (path in BROWSER_PATH, or one of the usual install paths). Mermaid is loaded from MERMAID_JS (a local
// mermaid.min.js path or URL), else from node_modules/mermaid in the repo or the client, else from the jsDelivr CDN (needs internet in the
// browser). Markdown is converted by the small converter below: headings, paragraphs, tables, lists, block quotes, fenced code, inline
// code, bold, italic and links, which is all report/report.md uses. An intermediate HTML file is written next to the PDF
// (<output>.html) so the result can be opened in a browser if the PDF step fails.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const out = resolve(process.argv[2] ?? 'docs/report/report.pdf');
mkdirSync(dirname(out), { recursive: true });

// ---------- Markdown to HTML ----------
const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
function inline(text) {
  const codes = [];
  let s = text.replace(/`([^`]+)`/g, (_, c) => { codes.push(c); return `\u0000${codes.length - 1}\u0000`; });
  s = esc(s)
    .replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (_, t, u) => `<a href="${u}">${t}</a>`)
    .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
    .replace(/(^|[\s(])\*([^*\s][^*]*)\*(?=[\s).,;:]|$)/g, '$1<em>$2</em>');
  return s.replace(/\u0000(\d+)\u0000/g, (_, i) => `<code>${esc(codes[Number(i)])}</code>`);
}

function markdownToHtml(md) {
  const lines = md.replace(/\r\n/g, '\n').split('\n');
  const html = [];
  let i = 0;
  const isTableRow = (l) => /^\s*\|.*\|\s*$/.test(l);
  const cells = (l) => l.trim().replace(/^\||\|$/g, '').split(/(?<!\\)\|/).map((c) => c.trim().replace(/\\\|/g, '|'));
  while (i < lines.length) {
    const line = lines[i];
    if (!line.trim()) { i++; continue; }
    const fence = line.match(/^```(\w*)/);
    if (fence) {
      const body = [];
      i++;
      while (i < lines.length && !lines[i].startsWith('```')) body.push(lines[i++]);
      i++;
      html.push(fence[1] === 'mermaid' ? `<pre class="mermaid">${esc(body.join('\n'))}</pre>` : `<pre><code>${esc(body.join('\n'))}</code></pre>`);
      continue;
    }
    const h = line.match(/^(#{1,4})\s+(.*)$/);
    if (h) { html.push(`<h${h[1].length}>${inline(h[2])}</h${h[1].length}>`); i++; continue; }
    if (/^---+\s*$/.test(line)) { html.push('<hr>'); i++; continue; }
    if (isTableRow(line) && i + 1 < lines.length && /^\s*\|[\s:|-]+\|\s*$/.test(lines[i + 1])) {
      const head = cells(line);
      i += 2;
      const rows = [];
      while (i < lines.length && isTableRow(lines[i])) rows.push(cells(lines[i++]));
      html.push(`<table><thead><tr>${head.map((c) => `<th>${inline(c)}</th>`).join('')}</tr></thead><tbody>${rows.map((r) => `<tr>${r.map((c) => `<td>${inline(c)}</td>`).join('')}</tr>`).join('')}</tbody></table>`);
      continue;
    }
    if (/^>\s?/.test(line)) {
      const q = [];
      while (i < lines.length && /^>\s?/.test(lines[i])) q.push(lines[i++].replace(/^>\s?/, ''));
      html.push(`<blockquote>${markdownToHtml(q.join('\n'))}</blockquote>`);
      continue;
    }
    const li = line.match(/^(\s*)([-*]|\d+\.)\s+(.*)$/);
    if (li) {
      const ordered = /\d/.test(li[2]);
      const items = [];
      while (i < lines.length) {
        const m = lines[i].match(/^(\s*)([-*]|\d+\.)\s+(.*)$/);
        if (m && m[1].length <= li[1].length + 1) { items.push(m[3]); i++; continue; }
        if (lines[i].trim() && /^\s{2,}\S/.test(lines[i]) && items.length) { items[items.length - 1] += ' ' + lines[i].trim(); i++; continue; }
        break;
      }
      html.push(`<${ordered ? 'ol' : 'ul'}>${items.map((t) => `<li>${inline(t)}</li>`).join('')}</${ordered ? 'ol' : 'ul'}>`);
      continue;
    }
    const para = [];
    while (i < lines.length && lines[i].trim() && !/^(#{1,4}\s|```|>\s?|\s*\|.*\|\s*$|\s*([-*]|\d+\.)\s+|---+\s*$)/.test(lines[i])) para.push(lines[i++]);
    if (!para.length) { para.push(lines[i++]); }
    html.push(`<p>${inline(para.join(' '))}</p>`);
  }
  return html.join('\n');
}

// ---------- Phase 1 report: reuse its own style and body ----------
const p1 = readFileSync('docs/report/report.html', 'utf8');
const p1Style = (p1.match(/<style>([\s\S]*?)<\/style>/) ?? [])[1] ?? '';
const p1Body = (p1.match(/<body>([\s\S]*)<\/body>/) ?? [])[1];
if (!p1Body) throw new Error('docs/report/report.html has no <body>: run node scripts/build-report.mjs first.');

// ---------- Phase 2 report ----------
const p2Body = markdownToHtml(readFileSync('report/report.md', 'utf8'));

// ---------- Mermaid source ----------
function mermaidSrc() {
  const candidates = [process.env.MERMAID_JS, 'node_modules/mermaid/dist/mermaid.min.js', 'src/Scraper.Client/node_modules/mermaid/dist/mermaid.min.js'].filter(Boolean);
  for (const c of candidates) {
    if (/^https?:/.test(c)) return c;
    if (existsSync(c)) return pathToFileURL(resolve(c)).href;
  }
  return 'https://cdn.jsdelivr.net/npm/mermaid@11/dist/mermaid.min.js';
}
const mermaidUrl = mermaidSrc();

const css = `${p1Style}
.phase2{break-before:page}
.phase2 h1{font-size:28px;margin:0 0 6px}
pre{background:#f3f4f6;padding:8px 10px;border-radius:4px;overflow:auto;font-size:11.5px;break-inside:avoid}
pre.mermaid{background:none;text-align:center;padding:0;margin:12px 0;break-inside:avoid}
blockquote{margin:10px 0;padding:2px 12px;border-left:3px solid #d1d5db;color:#374151}
ul,ol{padding-left:22px}li{margin:2px 0}
td,th{word-break:break-word}
.phase2 table{font-size:11.5px;break-inside:auto}tr{break-inside:avoid}
a{color:#1d4ed8;text-decoration:none}`;

const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>Distributed Web Scraper - Phase 1 and Phase 2 report</title><style>${css}</style></head><body>
<section class="phase1">${p1Body}</section>
<section class="phase2">${p2Body}</section>
<script src="${mermaidUrl}"></script>
<script>
  window.__mermaidDone = false;
  if (window.mermaid) {
    mermaid.initialize({ startOnLoad: false, theme: 'neutral', flowchart: { htmlLabels: true }, securityLevel: 'loose' });
    mermaid.run({ querySelector: 'pre.mermaid' }).then(() => { document.title += ' [diagrams rendered]'; window.__mermaidDone = true; })
      .catch((e) => { document.title += ' [mermaid error: ' + String(e).slice(0, 80) + ']'; });
  } else { document.title += ' [mermaid not loaded]'; }
</script></body></html>`;

const htmlPath = out.replace(/\.pdf$/i, '') + '.html';
writeFileSync(htmlPath, html);
console.log(`Wrote ${htmlPath} (mermaid from ${mermaidUrl})`);

const browser = [process.env.BROWSER_PATH,
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
  'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/usr/bin/google-chrome', '/usr/bin/chromium'].filter(Boolean).find(existsSync);
if (!browser) { console.log('No Edge/Chrome found: open the HTML file and print it to PDF.'); process.exit(0); }

// The headless launcher returns at once and the PDF appears a few seconds later (it needs the mermaid script to finish), so wait for the file
// and for its size to stop changing. The output file is removed first so an old PDF is never mistaken for the new one.
const profile = mkdtempSync(resolve(tmpdir(), 'final-report-'));
rmSync(out, { force: true });
execFileSync(browser, ['--headless=new', '--disable-gpu', '--no-pdf-header-footer', '--virtual-time-budget=20000', `--user-data-dir=${profile.replace(/\\/g, '/')}`,
  `--print-to-pdf=${out.replace(/\\/g, '/')}`, pathToFileURL(htmlPath).href], { stdio: 'ignore' });
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
let last = -1;
for (let waited = 0; waited < 120000; waited += 1000) {
  await wait(1000);
  const size = existsSync(out) ? statSync(out).size : 0;
  if (size > 0 && size === last) break;
  last = size;
}
if (!existsSync(out) || statSync(out).size === 0) { console.error('The browser did not write the PDF: open ' + htmlPath + ' and print it to PDF.'); process.exit(1); }
console.log(`Wrote ${out} (${statSync(out).size} bytes)`);
