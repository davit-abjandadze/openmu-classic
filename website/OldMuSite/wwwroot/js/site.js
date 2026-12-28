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
      if (e.target.closest('a')) {
        nav.classList.remove('open');
        toggle.setAttribute('aria-expanded', 'false');
      }
    });
  }

  // The session cookie can't be read here; account.js leaves this mark beside it, only for the text of the button.
  if (document.cookie.split('; ').includes('oldmu_signed_in=1')) {
    document.querySelectorAll('[data-signin-text]').forEach((el) => { el.textContent = t('Account'); });
  }

  // The Android app: always the latest from the update feed (publish-android-update.py). On an Android phone the
  // Download buttons outside the download step give the app instead of the Windows client.
  const apkUrl = '/updates/OldMu.apk';
  if (/Android/i.test(navigator.userAgent)) {
    document.querySelectorAll('[data-download]:not(.client-download)').forEach((link) => {
      link.removeAttribute('data-download');
      link.setAttribute('data-android-apk', '');
      link.href = apkUrl;
    });
  }

  // The feed's version and size beside the Android button; the link versioned, so no cache keeps an old app.
  async function showAndroidRelease() {
    const meta = document.querySelectorAll('[data-android-meta]');
    try {
      const response = await fetch('/updates/android-release.json', { cache: 'no-store' });
      const release = JSON.parse(atob((await response.json()).Payload));
      document.querySelectorAll('[data-android-apk]').forEach((link) => {
        link.href = `${apkUrl}?v=${encodeURIComponent(release.Version)}`;
      });
      if (!meta.length) return;
      const head = await fetch(`/updates/${release.Apk}.bin`, { method: 'HEAD', cache: 'no-store' });
      const megabytes = Math.round(Number(head.headers.get('Content-Length')) / (1024 * 1024));
      const size = megabytes > 0 ? ` · ${number(megabytes)} ${pick({ en: 'MB', ru: 'МБ', ka: 'MB', es: 'MB' })}` : '';
      meta.forEach((el) => { el.textContent = `v${release.Version}${size}`; });
    } catch {
      // The plain link still gives the latest app.
    }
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
            es: `En línea · ${count} ${status.players === 1 ? 'jugador' : 'jugadores'}`,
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
      ? pick({ en: 'now', ru: 'сейчас', ka: 'ახლა', es: 'ahora' })
      : pick({
        en: `in ${hours ? hours + ' h ' : ''}${minutes} min`,
        ru: `через ${hours ? hours + ' ч ' : ''}${minutes} мин`,
        ka: `${hours ? hours + ' სთ ' : ''}${minutes} წთ-ში`,
        es: `en ${hours ? hours + ' h ' : ''}${minutes} min`,
      });
    target.innerHTML = '';
    target.append(pick({ en: 'Next: ', ru: 'Далее: ', ka: 'შემდეგი: ', es: 'Siguiente: ' }));
    const b = document.createElement('b');
    b.textContent = best.name;
    target.append(b, pick({ en: ` at ${best.time} – ${left}`, ru: ` в ${best.time} · ${left}`, ka: ` ${best.time}-ზე · ${left}`, es: ` a las ${best.time} – ${left}` }));
  }

  loadStatus();
  showAndroidRelease();
  showNextEvent();
  setInterval(showNextEvent, 30000);
  setInterval(loadStatus, 60000);
})();
