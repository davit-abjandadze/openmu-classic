'use strict';

// All pages: while the Twitch channel of the admin page is live, its stream stays in a small window in the corner.
// Closed, only the logo is left, which opens the window again.
(() => {
  const { pick } = window.OldMuLocale;
  const texts = pick({
    en: { open: 'Open the stream', play: 'Watch the stream', full: 'Full screen', small: 'Exit full screen', close: 'Close the stream', live: 'Live' },
    ru: { open: 'Открыть стрим', play: 'Смотреть стрим', full: 'На весь экран', small: 'Выйти из полноэкранного режима', close: 'Закрыть стрим', live: 'В эфире' },
    ka: { open: 'სთრიმის გახსნა', play: 'სთრიმის ყურება', full: 'სრულ ეკრანზე გაშლა', small: 'სრული ეკრანიდან გამოსვლა', close: 'სთრიმის გათიშვა', live: 'ლაივი' },
    es: { open: 'Abrir el stream', play: 'Ver el stream', full: 'Pantalla completa', small: 'Salir de pantalla completa', close: 'Cerrar el stream', live: 'En directo' },
  });

  // The next page goes on like the last one: closed or playing. A new visit starts anew.
  const storageKey = 'oldmu-stream';
  function load() {
    try {
      return sessionStorage.getItem(storageKey);
    } catch {
      return null;
    }
  }

  function save(state) {
    try {
      sessionStorage.setItem(storageKey, state);
    } catch {
      // Without the storage (e.g. blocked by the browser) the choice lasts as long as the page.
    }
  }

  function element(tag, className, text) {
    const node = document.createElement(tag);
    node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function button(className, label) {
    const node = element('button', className);
    node.type = 'button';
    name(node, label);
    return node;
  }

  function name(node, label) {
    node.title = label;
    node.setAttribute('aria-label', label);
  }

  let twitchScript = null;
  function loadTwitch() {
    twitchScript ??= new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.src = 'https://player.twitch.tv/js/embed/v1.js';
      script.addEventListener('load', resolve);
      script.addEventListener('error', () => {
        twitchScript = null; // The next click tries again.
        reject(new Error('The player of Twitch could not be loaded.'));
      });
      document.head.append(script);
    });
    return twitchScript;
  }

  function show(channel) {
    const box = element('aside', 'stream');
    box.setAttribute('aria-label', 'Twitch');
    const logo = button('stream-logo', texts.open);
    logo.append(element('span', 'icon-twitch'));

    const link = element('a', 'stream-name', channel);
    link.href = `https://www.twitch.tv/${channel}`;
    link.target = '_blank';
    link.rel = 'noopener';
    link.prepend(element('span', 'icon-twitch'));
    const full = button('stream-full', texts.full);
    const close = button('stream-close', texts.close);
    const head = element('div', 'stream-head');
    head.append(link, element('span', 'stream-live', texts.live), full, close);

    const start = button('stream-play', texts.play);
    const preview = element('img', '');
    preview.alt = '';
    preview.loading = 'lazy'; // Not loaded while the window is closed.
    preview.src = `https://static-cdn.jtvnw.net/previews-ttv/live_user_${channel}-640x360.jpg`;
    start.append(preview, element('span', 'stream-icon'));
    const player = element('div', 'stream-player');
    player.append(start);

    const view = element('div', 'stream-window');
    view.append(head, player);
    box.append(logo, view);

    // The player is heavy and sets cookies of Twitch, so it only comes when somebody wants to watch.
    let playing = false;
    let twitch = null;
    async function play() {
      if (playing) return;
      playing = true;
      save('playing');
      start.remove();
      try {
        await loadTwitch();
      } catch {
        stop();
        return;
      }

      // It may have been closed, or closed and opened again, in the meantime.
      if (!playing || twitch) return;
      // Twitch only plays on the page which is named as the parent. Its own full screen button would stop the stream,
      // see resume(), so there's only the one of the window.
      twitch = new window.Twitch.Player(player, {
        channel, parent: [location.hostname], width: '100%', height: '100%', autoplay: true, allowfullscreen: false,
      });
      twitch.addEventListener(window.Twitch.Player.PAUSE, () => {
        pausedAt = Date.now();
        resume();
      });
    }

    function stop() {
      playing = false;
      twitch = null;
      player.replaceChildren(start);
    }

    // The player of Twitch pauses whenever it enters the full screen, and then takes no command for one to three seconds.
    // A pause at that moment isn't one of the visitor, so it's asked to go on until it does.
    let pausedAt = 0;
    let fullScreenAt = 0;
    let resumeTimer = null;
    function resume() {
      if (Math.abs(pausedAt - fullScreenAt) >= 1500) return;
      let tries = 12;
      clearInterval(resumeTimer);
      resumeTimer = setInterval(() => {
        if (twitch?.isPaused() && tries-- > 0) twitch.play();
        else clearInterval(resumeTimer);
      }, 400);
    }

    function expand(expanded) {
      box.classList.toggle('expanded', expanded);
      name(full, expanded ? texts.small : texts.full);
    }

    function leaveFullScreen() {
      expand(false);
      if (document.fullscreenElement) document.exitFullscreen();
    }

    start.addEventListener('click', play);
    full.addEventListener('click', () => {
      if (box.classList.contains('expanded')) {
        leaveFullScreen();
        return;
      }

      play();
      expand(true);
      // An iPhone has no full screen for pages; there the window fills the page.
      box.requestFullscreen?.().catch(() => {});
    });
    document.addEventListener('fullscreenchange', () => {
      expand(document.fullscreenElement === box);
      fullScreenAt = Date.now();
      resume();
    });

    close.addEventListener('click', () => {
      leaveFullScreen();
      stop();
      box.classList.add('closed');
      save('closed');
      logo.focus();
    });
    logo.addEventListener('click', () => {
      box.classList.remove('closed');
      play();
      close.focus();
    });

    // On a phone the window would cover the page, so it starts as the logo.
    const state = load();
    if (state === 'playing') play();
    else if (state === 'closed' || matchMedia('(max-width: 760px)').matches) box.classList.add('closed');
    document.body.append(box);
  }

  fetch('/api/stream', { cache: 'no-store' })
    .then((response) => response.ok ? response.json() : null)
    .then((stream) => { if (stream?.live) show(stream.channel); })
    .catch(() => {});
})();
