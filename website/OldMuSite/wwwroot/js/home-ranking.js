'use strict';

// The "Top Players" block of the home page: the top 10 of each board, filtered by class family.
(() => {
  const tabs = document.querySelector('[data-class-tabs]');
  const cards = [...document.querySelectorAll('[data-top-board]')];
  if (!tabs || cards.length === 0) return;

  const Classes = window.OldMuClasses;
  const { t, pick, number, page } = window.OldMuLocale;
  const columns = {
    olympiad: [], // anonymous until the Heroes are named: only the names and classes
    heroes: [(e) => e.score, (e) => e.wins, (e) => e.losses],
    characters: [(e) => e.resets, (e) => e.level],
    'pvp-week': [(e) => e.prestige, (e) => e.kills, (e) => e.deaths, (e) => e.assists],
    'pvp-all': [(e) => e.prestige, (e) => e.kills, (e) => e.deaths, (e) => e.assists],
  };
  const data = {};
  let filter = 'all';

  function message(card, text) {
    const row = document.createElement('tr');
    const td = document.createElement('td');
    td.className = 'empty';
    td.colSpan = card.querySelectorAll('thead th').length;
    td.textContent = t(text);
    row.append(td);
    card.querySelector('tbody').replaceChildren(row);
  }

  function render(card) {
    const board = card.dataset.topBoard;
    const link = card.querySelector('.see-all');
    link.href = page(`/ranking#${board}${filter === 'all' ? '' : '/' + filter}`);
    const entries = data[board];
    if (!entries) return;

    const matching = entries.filter((e) => Classes.matches(e.characterClass, filter));
    const participants = board === 'olympiad';
    if (matching.length === 0) {
      link.textContent = participants ? '' : t('Open ranking');
      message(card, participants
        ? pick({ en: 'Nobody has taken part this week yet.', ru: 'На этой неделе участников пока нет.', ka: 'ამ კვირაში მონაწილე ჯერ არ არის.' })
        : 'Nobody is ranked here yet.');
      return;
    }

    link.textContent = pick({
      en: `See all ${matching.length}`,
      ru: `${participants ? 'Все участники' : 'Весь рейтинг'} (${number(matching.length)})`,
      ka: `ყველას ნახვა (${number(matching.length)})`,
    });

    card.querySelector('tbody').replaceChildren(...matching.slice(0, 10).map((entry, index) => {
      const row = document.createElement('tr');
      const rank = document.createElement('td');
      rank.className = 'rank';
      rank.textContent = index + 1;
      const name = document.createElement('td');
      name.className = 'name';
      if (entry.online) {
        const dot = document.createElement('span');
        dot.className = 'dot online';
        dot.title = t('Online now');
        name.append(dot);
      }
      name.append(entry.name);
      const cls = document.createElement(participants ? 'td' : 'small');
      if (participants || board === 'heroes') {
        // The Olympiad counts the promotions of a class together, so its boards show the class family in words.
        cls.className = participants ? 'class' : 'class-line';
        cls.textContent = Classes.familyName(entry.characterClass);
      } else {
        cls.textContent = Classes.short(entry.characterClass);
        cls.title = t(entry.characterClass);
      }
      if (!participants) name.append(cls);
      if (entry.legend) {
        // The account has the Legend status, a reward of a donation. The narrow table has only room for a sign.
        const badge = document.createElement('span');
        badge.className = 'legend-badge';
        badge.textContent = '✦';
        badge.title = 'Legend';
        name.append(badge);
      }
      if (participants) row.append(name, cls); // no places: the list is alphabetical
      else row.append(rank, name);
      for (const value of columns[board]) {
        const td = document.createElement('td');
        td.className = 'num';
        td.textContent = number(value(entry));
        row.append(td);
      }
      return row;
    }));
  }

  Classes.renderTabs(tabs, filter, (family) => {
    filter = family;
    cards.forEach(render);
  });

  cards.forEach(async (card) => {
    message(card, 'Loading…');
    try {
      const response = await fetch(`/api/rankings/${card.dataset.topBoard}`, { cache: 'no-store' });
      const result = await response.json();
      if (!response.ok) throw new Error();
      data[card.dataset.topBoard] = result.entries;
      render(card);
    } catch {
      message(card, 'The ranking is not available right now.');
    }
  });
})();
