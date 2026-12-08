'use strict';

// Shared by all pages: mobile menu, server status, download/discord links, next event.
(() => {
  const { t, pick, number, playerLabel } = window.OldMuLocale;
  // The links to the same page in the other languages keep the query and the #hash (e.g. a ranking board).
  const languageLinks = [...document.querySelectorAll('[data-language-link]')].map((link) => [link, link.getAttribute('href')]);
  const syncLanguageLinks = () => {
    languageLinks.forEach(([link, page]) => { link.href = page + location.search + location.hash; });
  };
  syncLanguageLinks();
  window.addEventListener('hashchange', syncLanguageLinks);
  window.addEventListener('popstate', syncLanguageLinks);
  languageLinks.forEach(([link]) => link.addEventListener('click', syncLanguageLinks));

  const toggle = document.querySelector('.menu-toggle');
  const nav = document.querySelector('.nav');
  if (toggle && nav) {
    toggle.addEventListener('click', () => {
      const open = nav.classList.toggle('open');
      toggle.setAttribute('aria-expanded', String(open));
    });
    nav.addEventListener('click', (e) => {
      if (e.target.closest('a')) nav.classList.remove('open');
    });
  }

  async function loadStatus() {
    try {
      const response = await fetch('/api/status', { cache: 'no-store' });
      const status = await response.json();
      document.querySelectorAll('[data-status]').forEach((pill) => {
        pill.classList.toggle('online', status.online);
        pill.classList.toggle('offline', !status.online);
        const count = number(status.players);
        pill.querySelector('[data-status-text]').textContent = status.online
          ? pick({
            en: `Online · ${count} ${status.players === 1 ? 'player' : 'players'}`,
            ru: `${count} ${playerLabel(status.players)}`,
            ka: `ონლაინ · ${count} მოთამაშე`,
          })
          : t('Offline');
      });
      document.querySelectorAll('[data-online-badge]').forEach((badge) => {
        badge.hidden = !status.online;
        badge.querySelector('[data-online-count]').textContent = number(status.players);
        badge.querySelector('[data-online-label]').textContent = playerLabel(status.players);
      });
      if (status.downloadUrl) {
        document.querySelectorAll('[data-download]').forEach((link) => {
          link.href = status.downloadUrl;
          link.rel = 'noopener';
        });
      } else {
        document.querySelectorAll('[data-download-label]').forEach((link) => {
          link.textContent = t('Coming soon');
          link.removeAttribute('href');
        });
      }
      if (status.discordUrl) {
        document.querySelectorAll('[data-discord]').forEach((el) => {
          el.hidden = false;
          (el.matches('a') ? el : el.querySelector('a')).href = status.discordUrl;
        });
      }
    } catch {
      document.querySelectorAll('[data-status-text]').forEach((el) => { el.textContent = t('Status unknown'); });
    }
  }

  // Minutes since midnight in Tbilisi, whatever the visitor's own time zone is.
  function tbilisiMinutes() {
    const parts = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Tbilisi', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
      .formatToParts(new Date());
    const get = (type) => Number(parts.find((p) => p.type === type).value);
    return get('hour') * 60 + get('minute');
  }

  function showNextEvent() {
    const target = document.querySelector('[data-next-event]');
    if (!target) return;
    const now = tbilisiMinutes();
    let best = null;
    document.querySelectorAll('[data-times]').forEach((cell) => {
      const name = cell.parentElement.firstElementChild.textContent;
      cell.dataset.times.split(',').forEach((time) => {
        const [h, m] = time.split(':').map(Number);
        let wait = h * 60 + m - now;
        if (wait < 0) wait += 24 * 60;
        if (!best || wait < best.wait) best = { name, time, wait };
      });
    });
    if (!best) return;
    const hours = Math.floor(best.wait / 60);
    const minutes = best.wait % 60;
    const left = best.wait === 0
      ? pick({ en: 'now', ru: 'сейчас', ka: 'ახლა' })
      : pick({
        en: `in ${hours ? hours + ' h ' : ''}${minutes} min`,
        ru: `через ${hours ? hours + ' ч ' : ''}${minutes} мин`,
        ka: `${hours ? hours + ' სთ ' : ''}${minutes} წთ-ში`,
      });
    target.innerHTML = '';
    target.append(pick({ en: 'Next: ', ru: 'Далее: ', ka: 'შემდეგი: ' }));
    const b = document.createElement('b');
    b.textContent = best.name;
    target.append(b, pick({ en: ` at ${best.time} – ${left}`, ru: ` в ${best.time} · ${left}`, ka: ` ${best.time}-ზე · ${left}` }));
  }

  loadStatus();
  showNextEvent();
  setInterval(showNextEvent, 30000);
  setInterval(loadStatus, 60000);
})();
