'use strict';

// The vote page: marks the top lists which were opened today and leads to the next one. The top lists count the
// votes themselves and don't tell us about them, so this only helps the visitor to go through the whole list.
(() => {
  const { pick, number } = window.OldMuLocale;
  const storageKey = 'oldmu-vote-opened';
  const cards = [...document.querySelectorAll('[data-vote-site]')];
  const next = document.querySelector('[data-vote-next]');
  const done = document.querySelector('[data-vote-done]');
  let opened = new Set();
  let openedOn = '';

  const today = () => new Date().toDateString();

  function load() {
    openedOn = today();
    opened = new Set();
    try {
      const saved = JSON.parse(localStorage.getItem(storageKey));
      if (saved?.day === openedOn) opened = new Set(saved.sites);
    } catch {
      // Without the storage (e.g. blocked by the browser) the marks last as long as the page.
    }
  }

  function save() {
    try {
      localStorage.setItem(storageKey, JSON.stringify({ day: openedOn, sites: [...opened] }));
    } catch {
      // See load().
    }
  }

  function show() {
    cards.forEach((card) => card.classList.toggle('opened', opened.has(card.dataset.voteSite)));
    const left = cards.filter((card) => !opened.has(card.dataset.voteSite));
    const count = cards.length - left.length;
    document.querySelector('[data-vote-count]').textContent = `${number(count)} / ${number(cards.length)}`;
    document.querySelector('[data-vote-bar]').value = count;
    next.hidden = left.length === 0;
    if (left.length) next.href = left[0].querySelector('a').href;
    done.hidden = left.length > 0;
    done.textContent = left.length ? '' : pick({
      en: 'You went through the whole list today. Thank you! Come back tomorrow.',
      ru: 'Сегодня вы прошли весь список. Спасибо! Возвращайтесь завтра.',
      ka: 'დღეს მთელი სია გაიარეთ. გმადლობთ! დაბრუნდით ხვალ.',
      es: 'Hoy recorriste toda la lista. ¡Gracias! Vuelve mañana.',
    });
  }

  function open(card) {
    // The page may have stayed open over midnight.
    if (openedOn !== today()) load();
    opened.add(card.dataset.voteSite);
    save();
    show();
  }

  function onOpen(link, getCard) {
    const handler = (event) => {
      // The left and the middle button open the link; the right one only its menu.
      if (event.button > 1) return;
      const card = getCard();
      // After the browser has followed the link, because the next one gets another address.
      if (card) setTimeout(() => open(card));
    };
    link.addEventListener('click', handler);
    link.addEventListener('auxclick', handler);
  }

  cards.forEach((card) => onOpen(card.querySelector('a'), () => card));
  onOpen(next, () => cards.find((card) => !opened.has(card.dataset.voteSite)));
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden && openedOn !== today()) {
      load();
      show();
    }
  });

  load();
  show();
  document.querySelector('[data-vote-progress]').hidden = false;
})();
