/* ============================================================
   PalingMD live preview engine
   Renders Markdown (CommonMark + GFM + extended syntax) with:
   markdown-it + anchor/attrs/footnote/task-lists/mark/ins/sub/sup/
   deflist/emoji/container plugins, highlight.js and Mermaid diagrams.
   ============================================================ */
(function () {
  'use strict';

  /* resolved lazily in boot() — this script may load before <body> exists */
  var content = null;
  var hasHost = !!(window.chrome && window.chrome.webview);
  var md = null;
  var missing = [];

  function resolveContent() {
    if (!content) content = document.getElementById('content');
    return content;
  }

  function pick(names) {
    for (var i = 0; i < names.length; i++) {
      if (window[names[i]]) return window[names[i]];
    }
    missing.push(names[0]);
    return null;
  }

  /* markdown-it plugins are UMD bundles whose global names vary by build;
     try every plausible name so a rename never breaks rendering. */
  var P = {
    anchor:    pick(['markdownItAnchor', 'markdownitAnchor', 'markdownit-anchor']),
    attrs:     pick(['markdownItAttrs', 'markdownitAttrs', 'markdownit-attrs']),
    footnote:  pick(['markdownitFootnote', 'markdownItFootnote', 'markdownit-footnote']),
    tasklists: pick(['markdownitTaskLists', 'markdownItTaskLists', 'markdownit-task-lists']),
    mark:      pick(['markdownitMark', 'markdownItMark', 'markdownit-mark']),
    ins:       pick(['markdownitIns', 'markdownItIns', 'markdownit-ins']),
    sub:       pick(['markdownitSub', 'markdownItSub', 'markdownit-sub']),
    sup:       pick(['markdownitSup', 'markdownItSup', 'markdownit-sup']),
    deflist:   pick(['markdownitDeflist', 'markdownitDefList', 'markdownItDeflist', 'markdownItDefList']),
    emoji:     pick(['markdownitEmoji', 'markdownItEmoji', 'markdownitEmojiFull']),
    container: pick(['markdownitContainer', 'markdownItContainer', 'markdownit-container'])
  };

  var ALERTS = {
    note:      { label: 'Note',      icon: '\u2139\uFE0F' },
    tip:       { label: 'Tip',       icon: '\uD83D\uDCA1' },
    important: { label: 'Important', icon: '\uD83D\uDCCC' },
    warning:   { label: 'Warning',   icon: '\u26A0\uFE0F' },
    caution:   { label: 'Caution',    icon: '\u26D4\uFE0F' }
  };

  function escapeHtml(s) {
    return String(s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function slugify(s) {
    return String(s).trim().toLowerCase()
      .replace(/[^\p{L}\p{N}\s_\-]/gu, '')
      .replace(/\s+/g, '-');
  }

  /* ---------- GitHub-style alerts:  > [!NOTE] ---------- */
  function alertCoreRule(state) {
    var tokens = state.tokens;
    for (var i = 0; i < tokens.length; i++) {
      if (tokens[i].type !== 'blockquote_open') continue;
      if (i + 2 >= tokens.length) continue;
      if (tokens[i + 1].type !== 'paragraph_open' || tokens[i + 2].type !== 'inline') continue;
      var m = /^\s*\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\][ \t]*(\n|$)/.exec(tokens[i + 2].content);
      if (!m) continue;
      var kind = m[1].toLowerCase();
      var info = ALERTS[kind];
      var rest = tokens[i + 2].content.slice(m[0].length);
      tokens[i + 2].content = '**' + info.icon + ' ' + info.label + '**' + (rest ? '\n' + rest : '');
      tokens[i].meta = { alert: kind };
      var depth = 0;
      for (var j = i + 1; j < tokens.length; j++) {
        if (tokens[j].type === 'blockquote_open') { depth++; continue; }
        if (tokens[j].type === 'blockquote_close') {
          if (depth === 0) { tokens[j].meta = { alert: kind }; break; }
          depth--;
        }
      }
    }
  }

  /* ---------- ::: note / tip / info / warning / danger containers ---------- */
  function containerDefs() {
    return [
      ['note',    'Note',    '\u2139\uFE0F'],
      ['tip',     'Tip',     '\uD83D\uDCA1'],
      ['info',    'Info',    '\uD83D\uDDC2\uFE0F'],
      ['warning', 'Warning', '\u26A0\uFE0F'],
      ['danger',  'Danger',  '\u2620\uFE0F']
    ];
  }

  function buildMd() {
    var m = window.markdownit({
      html: true,          // allow inline HTML (<u>, <img>, <a id>...)
      linkify: true,       // bare URLs become links (extended syntax)
      breaks: false,       // standard: line breaks need two spaces or <br>
      typographer: false,
      highlight: function (str, lang) {
        if (window.hljs && lang && window.hljs.getLanguage(lang)) {
          try { return window.hljs.highlight(str, { language: lang, ignoreIllegals: true }).value; }
          catch (e) { /* fall back to plain escaping */ }
        }
        return ''; // empty string = let markdown-it escape the code
      }
    });

    /* allow data: URIs so base64-embedded images render */
    m.validateLink = function () { return true; };

    if (P.attrs) m.use(P.attrs);
    if (P.anchor) m.use(P.anchor, { slugify: slugify, level: [1, 2, 3, 4, 5, 6] });
    if (P.footnote) m.use(P.footnote);
    if (P.tasklists) m.use(P.tasklists, { enabled: false, label: false });
    if (P.mark) m.use(P.mark);
    if (P.ins) m.use(P.ins);
    if (P.sub) m.use(P.sub);
    if (P.sup) m.use(P.sup);
    if (P.deflist) m.use(P.deflist);
    if (P.emoji) m.use(P.emoji);

    if (P.container) {
      var defs = containerDefs();
      for (var c = 0; c < defs.length; c++) {
        (function (name, title, icon) {
          m.use(P.container, name, {
            render: function (tokens, idx) {
              if (tokens[idx].nesting === 1) {
                return '<div class="callout callout-' + name + '"><div class="callout-title">' + icon + ' ' + title + '</div>\n';
              }
              return '</div>\n';
            }
          });
        })(defs[c][0], defs[c][1], defs[c][2]);
      }
    }

    m.core.ruler.after('block', 'palingmd_alerts', alertCoreRule);

    m.renderer.rules.blockquote_open = function (tokens, idx, options, env, self) {
      var a = tokens[idx].meta && tokens[idx].meta.alert;
      if (a) return '<div class="alert alert-' + a + '">\n';
      return self.renderToken(tokens, idx, options);
    };
    m.renderer.rules.blockquote_close = function (tokens, idx, options, env, self) {
      var a = tokens[idx].meta && tokens[idx].meta.alert;
      if (a) return '</div>\n';
      return self.renderToken(tokens, idx, options);
    };

    /* Strikethrough (~~text~~ → <del>) — markdown-it has no built-in support,
       so add a small inline rule after emphasis. */
    m.inline.ruler.after('emphasis', 'strikethrough', function (state, silent) {
      var pos = state.pos, max = state.posMax, start, token;
      if (state.src.charCodeAt(pos) !== 0x7E || state.src.charCodeAt(pos + 1) !== 0x7E) return false;
      start = pos;
      pos += 2;
      while (pos < max) {
        if (state.src.charCodeAt(pos) === 0x7E && state.src.charCodeAt(pos + 1) === 0x7E) {
          if (!silent) {
            token = state.push('del_open', 'del', 1);
            token.markup = '~~';
            token = state.push('text', '', 0);
            token.content = state.src.slice(start + 2, pos);
            token = state.push('del_close', 'del', -1);
            token.markup = '~~';
          }
          state.pos = pos + 2;
          return true;
        }
        pos++;
      }
      return false;
    });

    /* Mermaid diagram fences render as live diagrams */
    var baseFence = m.renderer.rules.fence;
    m.renderer.rules.fence = function (tokens, idx, options, env, self) {
      var lang = (tokens[idx].info || '').trim().split(/\s+/)[0].toLowerCase();
      if (lang === 'mermaid') {
        return '<div class="mermaid">' + m.utils.escapeHtml(tokens[idx].content) + '</div>\n';
      }
      return baseFence(tokens, idx, options, env, self);
    };

    return m;
  }

  /* ---------- [TOC] ---------- */
  function buildToc() {
    var headings = content.querySelectorAll('h1,h2,h3,h4,h5,h6');
    if (!headings.length) return null;
    var ul = document.createElement('ul');
    headings.forEach(function (h) {
      var level = parseInt(h.tagName[1], 10);
      var li = document.createElement('li');
      li.style.marginLeft = ((level - 1) * 16) + 'px';
      var a = document.createElement('a');
      a.href = '#' + (h.id || '');
      a.textContent = h.textContent;
      li.appendChild(a);
      ul.appendChild(li);
    });
    return ul;
  }

  function decorateToc() {
    var ps = content.querySelectorAll('p');
    for (var i = 0; i < ps.length; i++) {
      if (ps[i].textContent.trim() !== '[TOC]') continue;
      var box = document.createElement('div');
      box.className = 'toc';
      var title = document.createElement('div');
      title.className = 'toc-title';
      title.textContent = 'Table of Contents';
      box.appendChild(title);
      var list = buildToc();
      if (list) box.appendChild(list);
      else box.appendChild(document.createTextNode('(no headings found)'));
      ps[i].replaceWith(box);
    }
  }

  /* ---------- Mermaid ---------- */
  function initMermaid() {
    if (!window.mermaid) return;
    try {
      window.mermaid.initialize({
        startOnLoad: false,
        securityLevel: 'loose',
        theme: 'default',
        fontFamily: 'Segoe UI, Helvetica, Arial, sans-serif',
        flowchart: { useMaxWidth: true },
        sequence: { useMaxWidth: true }
      });
    } catch (e) {
      console.error('mermaid init failed', e);
    }
  }

  function runMermaid() {
    var list = content.querySelectorAll('.mermaid');
    var nodes = [];
    list.forEach(function (n) { nodes.push(n); });
    if (!nodes.length) return Promise.resolve();
    if (!window.mermaid) {
      nodes.forEach(function (n) { n.classList.add('diagram-error'); });
      return Promise.resolve();
    }
    return window.mermaid.run({ nodes: nodes, suppressErrors: true }).then(function () {
      nodes.forEach(function (n) {
        if (!n.querySelector('svg')) n.classList.add('diagram-error');
      });
    }, function () {
      nodes.forEach(function (n) {
        if (!n.querySelector('svg')) n.classList.add('diagram-error');
      });
    });
  }

  /* ---------- render pipeline ---------- */
  function render(text, done) {
    if (!md) return;
    if (!resolveContent()) return;
    try {
      content.innerHTML = md.render(text);
    } catch (e) {
      content.innerHTML = '<p style="color:#CF222E">Render error: ' + escapeHtml(String(e && e.message || e)) + '</p>';
    }
    decorateToc();
    var p = runMermaid();
    if (done) p.then(function () { done(); }, function () { done(); });
  }

  function doExport(text, title) {
    render(text, function () {
      Promise.all([
        fetch('preview.css').then(function (r) { return r.text(); }),
        fetch('highlight-github.css').then(function (r) { return r.text(); })
      ]).then(function (css) {
        var html =
          '<!DOCTYPE html>\n<html lang="en">\n<head>\n<meta charset="utf-8">\n' +
          '<meta name="viewport" content="width=device-width, initial-scale=1">\n' +
          '<title>' + escapeHtml(title || 'Document') + '</title>\n' +
          '<style>\n' + css[1] + '\n' + css[0] + '\n' +
          'html,body{background:#fff}\nbody{display:flex;justify-content:center}\n' +
          '.markdown-body{max-width:860px;width:100%;box-sizing:border-box;padding:40px 36px}\n' +
          '</style>\n</head>\n<body>\n' +
          '<article class="markdown-body">\n' + content.innerHTML + '\n</article>\n</body>\n</html>';
        post({ type: 'exportResult', html: html });
      });
    });
  }

  /* ---------- host <-> page messaging ---------- */
  function post(obj) {
    if (hasHost) window.chrome.webview.postMessage(obj);
  }

  document.addEventListener('click', function (e) {
    var el = e.target;
    while (el && el !== content && !(el instanceof HTMLAnchorElement)) el = el.parentElement;
    if (!el || !(el instanceof HTMLAnchorElement)) return;
    var href = el.getAttribute('href') || '';
    if (/^(https?:|mailto:)/i.test(href) && hasHost) {
      e.preventDefault();
      post({ type: 'openExternal', url: href });
    }
  });

  function onHostMessage(e) {
    var d = e.data;
    if (!d || !d.type) return;
    if (d.type === 'render') {
      render(d.text);
    } else if (d.type === 'scroll') {
      var de = document.documentElement;
      var max = de.scrollHeight - de.clientHeight;
      if (max > 0 && typeof d.ratio === 'number') de.scrollTop = d.ratio * max;
    } else if (d.type === 'exportHtml') {
      doExport(d.text, d.title);
    }
  }

  /* ---------- fallback demo when opened in a plain browser ---------- */
  var DEMO = [
    '# PalingMD preview test',
    '',
    'This page was opened **without the PalingMD host** — showing the built-in demo.',
    '',
    '| Col A | Col B |',
    '| :--- | ---: |',
    '| one | 2 |',
    '| three | 4 |',
    '',
    '```mermaid',
    'flowchart TD',
    '    A(["Start"]) --> B{"OK?"}',
    '    B -- Yes --> C(["Done"])',
    '    B -- No --> A',
    '```',
    ''
  ].join('\n');

  function boot() {
    resolveContent();
    if (window.markdownit) {
      md = buildMd();
    } else {
      content.innerHTML = '<p style="color:#CF222E">markdown-it failed to load.</p>';
    }
    initMermaid();
    if (missing.length) console.warn('PalingMD preview - missing plugins:', missing.join(', '));
    window.__palingmdMissing = missing; /* diagnostics */
    if (hasHost) {
      window.chrome.webview.addEventListener('message', onHostMessage);
      post({ type: 'ready' });
    } else {
      render(DEMO);
    }
  }

  window.__palingmdRender = render; /* handy for testing */
  document.addEventListener('DOMContentLoaded', boot);
})();
