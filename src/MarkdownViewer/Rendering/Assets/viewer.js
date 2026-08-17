/*
 * Page-side controller.
 *
 * The shell page is loaded once per window and never navigates again. Switching tabs
 * posts a new HTML fragment in over the message channel and swaps it into #doc, which
 * costs a few milliseconds instead of the ~60ms a full navigation would spend
 * re-parsing the shell and re-running this script.
 */
(() => {
  'use strict';

  const doc = document.getElementById('doc');
  const post = (message) => window.chrome.webview.postMessage(message);

  // ---- find -----------------------------------------------------------------

  /*
   * Uses the CSS Custom Highlight API, so matches never touch the DOM. Wrapping hits
   * in <mark> elements would mutate the document we are about to re-render and would
   * need unwinding on every keystroke.
   */
  const find = {
    ranges: [],
    index: -1,
    supported: typeof CSS !== 'undefined' && !!CSS.highlights,
  };

  /** Flattens #doc into one string plus a node offset table, so matches can span elements. */
  const buildTextIndex = () => {
    const walker = document.createTreeWalker(doc, NodeFilter.SHOW_TEXT);
    const entries = [];
    let text = '';
    let node;

    while ((node = walker.nextNode()) !== null) {
      // Skip whitespace-only nodes between block elements; they inflate the index
      // and can never contain a match on their own.
      if (node.data.trim() === '') continue;
      entries.push({ node, start: text.length });
      text += node.data;
    }

    return { text, entries };
  };

  /** Last entry whose start is <= offset. */
  const locate = (entries, offset) => {
    let low = 0;
    let high = entries.length - 1;
    while (low < high) {
      const mid = (low + high + 1) >> 1;
      if (entries[mid].start <= offset) low = mid;
      else high = mid - 1;
    }
    return entries[low];
  };

  const paintFind = () => {
    if (!find.supported) return;

    const others = find.ranges.filter((_, i) => i !== find.index);
    CSS.highlights.set('find', new Highlight(...others));

    const active = find.ranges[find.index];
    if (active) CSS.highlights.set('find-active', new Highlight(active));
    else CSS.highlights.delete('find-active');
  };

  const revealActive = () => {
    const active = find.ranges[find.index];
    if (!active) return;

    const box = active.getBoundingClientRect();
    const margin = window.innerHeight * 0.3;
    if (box.top < margin || box.bottom > window.innerHeight - margin) {
      window.scrollBy({ top: box.top - margin, behavior: 'instant' });
    }
  };

  const clearFind = () => {
    find.ranges = [];
    find.index = -1;
    if (find.supported) {
      CSS.highlights.delete('find');
      CSS.highlights.delete('find-active');
    }
  };

  const runFind = (query, caseSensitive) => {
    clearFind();
    if (!query) {
      post({ type: 'findResult', count: 0, index: 0 });
      return;
    }

    const { text, entries } = buildTextIndex();
    if (entries.length === 0) {
      post({ type: 'findResult', count: 0, index: 0 });
      return;
    }

    const haystack = caseSensitive ? text : text.toLowerCase();
    const needle = caseSensitive ? query : query.toLowerCase();

    for (let at = haystack.indexOf(needle); at !== -1; at = haystack.indexOf(needle, at + needle.length)) {
      const end = at + needle.length;
      const startEntry = locate(entries, at);
      const endEntry = locate(entries, end - 1);

      const range = document.createRange();
      range.setStart(startEntry.node, at - startEntry.start);
      range.setEnd(endEntry.node, end - endEntry.start);
      find.ranges.push(range);
    }

    // Start from whatever is nearest the top of the viewport rather than the top of
    // the document — the user is usually looking at the passage they mean.
    if (find.ranges.length > 0) {
      find.index = find.ranges.findIndex((r) => r.getBoundingClientRect().top >= 0);
      if (find.index === -1) find.index = 0;
    }

    paintFind();
    revealActive();
    post({ type: 'findResult', count: find.ranges.length, index: find.index + 1 });
  };

  const stepFind = (delta) => {
    if (find.ranges.length === 0) return;
    const count = find.ranges.length;
    find.index = (find.index + delta + count) % count;
    paintFind();
    revealActive();
    post({ type: 'findResult', count, index: find.index + 1 });
  };

  // ---- scroll ---------------------------------------------------------------

  /*
   * Reported on a timer rather than every scroll event: the host only needs this to
   * restore position on tab switch and to hand off to a torn-off window.
   */
  let scrollTimer = 0;
  let lastReported = -1;

  window.addEventListener('scroll', () => {
    if (scrollTimer) return;
    scrollTimer = setTimeout(() => {
      scrollTimer = 0;
      if (Math.abs(window.scrollY - lastReported) < 1) return;
      lastReported = window.scrollY;
      post({ type: 'scroll', value: window.scrollY });
    }, 150);
  }, { passive: true });

  // ---- links ----------------------------------------------------------------

  doc.addEventListener('click', (event) => {
    const link = event.target.closest('a[href]');
    if (!link) return;

    event.preventDefault();
    const href = link.getAttribute('href');

    if (href.startsWith('#')) {
      const target = document.getElementById(decodeURIComponent(href.slice(1)));
      if (target) target.scrollIntoView({ behavior: 'smooth', block: 'start' });
      return;
    }

    // Everything else is the host's decision: a sibling .md opens in a tab, anything
    // else goes to the shell.
    post({ type: 'link', href });
  });

  // A missing image should read as a labelled gap, not a silent blank.
  doc.addEventListener('error', (event) => {
    const image = event.target;
    if (image.tagName !== 'IMG' || image.classList.contains('broken')) return;
    image.classList.add('broken');
    image.replaceWith(Object.assign(document.createElement('span'), {
      className: 'broken',
      textContent: 'Image not found: ' + (image.getAttribute('alt') || image.dataset.src || ''),
    }));
  }, true);

  // ---- shortcuts ------------------------------------------------------------

  /*
   * The WinForms WebView2 control exposes no accelerator hook, and keys pressed while
   * the document has focus never reach the window. Only the combinations the window
   * actually implements are intercepted, so Ctrl+C, Ctrl+A and zoom keep working.
   */
  const SHORTCUTS = new Set([
    'ctrl+f', 'ctrl+o', 'ctrl+w', 'ctrl+e', 'ctrl+d',
    'f3', 'shift+f3', 'f5', 'ctrl+tab', 'ctrl+shift+tab', 'escape',
  ]);

  window.addEventListener('keydown', (event) => {
    const parts = [];
    if (event.ctrlKey) parts.push('ctrl');
    if (event.shiftKey) parts.push('shift');
    if (event.altKey) parts.push('alt');
    parts.push(event.key.toLowerCase());

    const combo = parts.join('+');
    if (!SHORTCUTS.has(combo)) return;

    event.preventDefault();
    post({ type: 'shortcut', combo });
  }, true);

  // ---- host messages --------------------------------------------------------

  window.chrome.webview.addEventListener('message', (event) => {
    const message = event.data;

    switch (message.type) {
      case 'render':
        clearFind();
        doc.innerHTML = message.html;
        window.highlightAll(doc);
        // Restore after layout so the target offset actually exists.
        requestAnimationFrame(() => {
          window.scrollTo({ top: message.scroll || 0, behavior: 'instant' });
          lastReported = window.scrollY;
        });
        break;

      case 'theme':
        document.documentElement.dataset.theme = message.theme;
        break;

      case 'scrollTo': {
        const target = document.getElementById(message.anchor);
        if (target) target.scrollIntoView({ behavior: 'smooth', block: 'start' });
        break;
      }

      case 'find':
        runFind(message.query, message.caseSensitive);
        break;

      case 'findStep':
        stepFind(message.delta);
        break;

      case 'findClear':
        clearFind();
        break;
    }
  });

  post({ type: 'ready' });
})();
