'use strict';

// The home page: the countdown to the opening and the latest news, both edited on the admin page.
(() => {
  const { russian } = window.OldMuLocale;
  const countdown = document.querySelector('[data-countdown]');
  const newsSection = document.querySelector('[data-news-section]');
  const newsList = document.querySelector('[data-news-list]');
  const locale = russian ? 'ru-RU' : 'en-GB';

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function startCountdown(openingUtc) {
    const opening = new Date(openingUtc).getTime();
    if (!countdown || !(opening > Date.now())) return;

    countdown.querySelector('[data-countdown-date]').textContent = new Intl.DateTimeFormat(locale, {
      timeZone: 'Asia/Tbilisi', day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit',
    }).format(opening) + (russian ? ' (по Тбилиси)' : ' (Tbilisi time)');
    const parts = ['days', 'hours', 'minutes', 'seconds'].map((name) => countdown.querySelector(`[data-countdown-${name}]`));
    countdown.hidden = false;

    const tick = () => {
      const left = Math.max(0, Math.floor((opening - Date.now()) / 1000));
      [Math.floor(left / 86400), Math.floor(left / 3600) % 24, Math.floor(left / 60) % 60, left % 60]
        .forEach((value, i) => { parts[i].textContent = String(value).padStart(2, '0'); });
      if (left === 0) {
        clearInterval(timer);
        countdown.querySelector('[data-countdown-title]').textContent = russian ? 'Сервер открыт!' : 'The server is open!';
      }
    };
    const timer = setInterval(tick, 1000);
    tick();
  }

  function showNews(posts) {
    if (!newsSection || !posts.length) return;
    const date = new Intl.DateTimeFormat(locale, { dateStyle: 'long', timeZone: 'UTC' });
    newsList.replaceChildren(...posts.map((post) => {
      const article = element('article', 'news-post');
      const text = (russian && post.textRu) || post.textEn;
      article.append(
        element('time', '', date.format(new Date(post.dateUtc))),
        element('h3', '', (russian && post.titleRu) || post.titleEn),
      );
      if (text) article.append(element('p', '', text));
      return article;
    }));
    newsSection.hidden = false;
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
