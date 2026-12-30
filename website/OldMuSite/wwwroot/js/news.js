'use strict';

// The home page: the countdown to the opening and the latest news, both edited on the admin page.
(() => {
  const { language, georgian, georgianDate, pick } = window.OldMuLocale;
  const countdown = document.querySelector('[data-countdown]');
  const newsSection = document.querySelector('[data-news-section]');
  const newsList = document.querySelector('[data-news-list]');
  const locale = { en: 'en-GB', ru: 'ru-RU', ka: 'ka-GE', es: 'es-ES' }[language];

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function startCountdown(openingUtc) {
    const opening = new Date(openingUtc).getTime();
    if (!countdown || !(opening > Date.now())) return;

    const openingText = georgian
      ? georgianDate(opening, { timeZone: 'Asia/Tbilisi', year: false, time: true })
      : new Intl.DateTimeFormat(locale, { timeZone: 'Asia/Tbilisi', day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit' }).format(opening);
    countdown.querySelector('[data-countdown-date]').textContent = openingText
      + pick({ en: ' (Tbilisi time)', ru: ' (по Тбилиси)', ka: ' (თბილისის დროით)', es: ' (hora de Tiflis)' });
    const parts = ['days', 'hours', 'minutes', 'seconds'].map((name) => countdown.querySelector(`[data-countdown-${name}]`));
    countdown.hidden = false;

    const tick = () => {
      const left = Math.max(0, Math.floor((opening - Date.now()) / 1000));
      [Math.floor(left / 86400), Math.floor(left / 3600) % 24, Math.floor(left / 60) % 60, left % 60]
        .forEach((value, i) => { parts[i].textContent = String(value).padStart(2, '0'); });
      if (left === 0) {
        clearInterval(timer);
        countdown.querySelector('[data-countdown-title]').textContent = pick({ en: 'The server is open!', ru: 'Сервер открыт!', ka: 'სერვერი გაიხსნა!', es: '¡El servidor está abierto!' });
      }
    };
    const timer = setInterval(tick, 1000);
    tick();
  }

  // Keep user-supplied text out of HTML, including the optional emphasis.
  function appendText(parent, text) {
    let last = 0;
    for (const match of text.matchAll(/\*\*([^*\r\n]+)\*\*/g)) {
      parent.append(text.slice(last, match.index), element('strong', '', match[1]));
      last = match.index + match[0].length;
    }
    parent.append(text.slice(last));
  }

  function textWithLinks(text) {
    const paragraph = element('p');
    let last = 0;
    // A plain address, or [text](/page) for a page of this site.
    for (const match of text.matchAll(/\[([^\]\r\n]+)\]\((\/(?!\/)[^\s()\\]*)\)|https?:\/\/[^\s<>"]+[^\s<>".,;:!?)»“”]/g)) {
      appendText(paragraph, text.slice(last, match.index));
      const address = match[2] ?? match[0];
      const link = element('a', '', match[1] ?? match[0]);
      link.href = address;
      if (new URL(address, location.origin).origin !== location.origin) link.rel = 'noopener';
      paragraph.append(link);
      last = match.index + match[0].length;
    }
    appendText(paragraph, text.slice(last));
    return paragraph;
  }

  function showNews(posts) {
    if (!newsSection || !posts.length) return;
    const longDate = new Intl.DateTimeFormat(locale, { dateStyle: 'long', timeZone: 'UTC' });
    const date = (value) => georgian ? georgianDate(value, { timeZone: 'UTC' }) : longDate.format(value);
    newsList.replaceChildren(...posts.map((post) => {
      const article = element('article', 'news-post');
      // A post without a text in the page's language shows the English one.
      const text = pick({ en: post.textEn, ru: post.textRu, ka: post.textKa, es: post.textEs }) || post.textEn;
      article.append(
        element('time', '', date(new Date(post.dateUtc))),
        element('h3', '', pick({ en: post.titleEn, ru: post.titleRu, ka: post.titleKa, es: post.titleEs }) || post.titleEn),
      );
      const banner = text?.match(/^!\[([^\]\r\n]*)\]\((\/img\/news\/[\w-]+\.(?:png|jpe?g|webp))\)\s*/i);
      if (banner) {
        const image = element('img', 'news-banner');
        image.alt = banner[1];
        image.src = banner[2];
        image.loading = 'lazy';
        // Reserve the banner space before the lazy image enters the viewport.
        image.style.aspectRatio = 'auto 16 / 9';
        article.append(image);
      }
      const body = banner ? text.slice(banner[0].length) : text;
      if (body) article.append(textWithLinks(body));
      return article;
    }));
    newsSection.hidden = false;

    // News arrives after the browser may already have followed a section link.
    const target = document.querySelector('section:target');
    if (target && (newsSection.compareDocumentPosition(target) & Node.DOCUMENT_POSITION_FOLLOWING)) {
      requestAnimationFrame(() => {
        if (target.matches(':target')) target.scrollIntoView({ behavior: 'instant' });
      });
    }
  }

  fetch('/api/news', { cache: 'no-store' })
    .then((response) => response.ok ? response.json() : null)
    .then((news) => {
      if (!news) return;
      if (news.openingUtc) startCountdown(news.openingUtc);
      showNews(news.posts || []);
    })
    .catch(() => {});
})();
