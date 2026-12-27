'use strict';

// The ranking page: one table per board, chosen by the tabs (and the #hash, so a board can be linked).
(() => {
  const head = document.querySelector('[data-head]');
  const body = document.querySelector('[data-body]');
  const note = document.querySelector('[data-note]');
  const search = document.querySelector('[data-search]');
  const tabs = [...document.querySelectorAll('[data-board]')];
  const onlineCount = document.querySelector('[data-online-now] [data-online-count]');
  const onlineLabel = document.querySelector('[data-online-now] [data-online-label]');

  const { t, pick, number, playerLabel } = window.OldMuLocale;

  const boards = {
    characters: {
      note: 'The best characters by resets, then level.',
      columns: [['Resets', (e) => number(e.resets)], ['Level', (e) => number(e.level)]],
    },
    olympiad: {
      note: pick({
        en: 'Everybody who took part this week, in alphabetical order. The results stay hidden until the Heroes are named on Monday at 00:00 in Tbilisi.',
        ka: 'ამ კვირის ყველა მონაწილე, ანბანის მიხედვით. შედეგები დამალულია, სანამ ორშაბათს 00:00-ზე (თბილისის დროით) გმირები არ გამოვლინდებიან.',
        ru: 'Все участники недели по алфавиту. Результаты скрыты до понедельника, 00:00 по Тбилиси, когда станут известны Герои.',
      }),
      columns: [],
      places: false, // anonymous until the Heroes are named: only the names and classes
      classFamily: true,
      empty: pick({ en: 'Nobody has taken part this week yet.', ru: 'На этой неделе участников пока нет.', ka: 'ამ კვირაში მონაწილე ჯერ არ არის.' }),
    },
    heroes: {
      note: 'Olympiad Hall of Fame. Class Heroes hold the title until Monday at midnight in Tbilisi.',
      classFamily: true,
      columns: [['Score', (e) => number(e.score)], ['Wins', (e) => number(e.wins)], ['Losses', (e) => number(e.losses)]],
    },
    'pvp-week': {
      note: 'PvP prestige of this week – kill players on the PvP spots and win duels. Resets every week.',
      columns: [['Prestige', (e) => number(e.prestige)], ['Kills', (e) => number(e.kills)], ['Deaths', (e) => number(e.deaths)]],
    },
    'pvp-all': {
      note: 'PvP prestige of all time.',
      columns: [['Prestige', (e) => number(e.prestige)], ['Kills', (e) => number(e.kills)], ['Deaths', (e) => number(e.deaths)]],
    },
    'devil-square': {
      note: 'The sum of all Devil Square scores of a character.',
      columns: [['Score', (e) => number(e.score)], ['Games', (e) => number(e.games)]],
    },
    'blood-castle': {
      note: 'The sum of all Blood Castle scores of a character.',
      columns: [['Score', (e) => number(e.score)], ['Games', (e) => number(e.games)]],
    },
  };

  const Classes = window.OldMuClasses;
  const classTabs = document.querySelector('[data-class-tabs]');
  let current = null;
  const onlineButton = document.querySelector('[data-online-only]');
  let family = 'all';
  let onlineOnly = false;
  let entries = [];
  let request = 0;

  function cell(row, text, className) {
    const td = document.createElement('td');
    if (className) td.className = className;
    td.textContent = text;
    row.append(td);
    return td;
  }

  // The account of the character has the Legend status, a reward of a donation.
  function legendBadge() {
    const badge = document.createElement('span');
    badge.className = 'legend-badge';
    badge.textContent = 'Legend';
    return badge;
  }

  const titles = (board) => [...(boards[board].places === false ? [] : ['#']), 'Character', 'Class', ...boards[board].columns.map((c) => c[0])];

  // Phones have only room for the class if there is nothing else to show.
  const classColumn = (board) => boards[board].columns.length === 0 ? 'class wide' : 'class';

  function renderHead(board) {
    const row = document.createElement('tr');
    for (const title of titles(board)) {
      const th = document.createElement('th');
      if (title === 'Class') th.className = classColumn(board);
      th.textContent = t(title);
      row.append(th);
    }
    head.replaceChildren(row);
  }

  function emptyText(filter) {
    if (filter || family !== 'all') return 'No character found.';
    return onlineOnly ? 'None of these characters is online now.' : boards[current].empty || 'Nobody is ranked here yet.';
  }

  function renderBody() {
    const { columns, places = true, classFamily } = boards[current];
    const filter = search.value.trim().toLowerCase();
    const matching = entries.filter((e) => Classes.matches(e.characterClass, family) && (!onlineOnly || e.online));
    const shown = matching.filter((e) => !filter || e.name.toLowerCase().includes(filter));
    if (shown.length === 0) {
      const row = document.createElement('tr');
      const td = cell(row, t(emptyText(filter)), 'empty');
      td.colSpan = titles(current).length;
      body.replaceChildren(row);
      return;
    }

    // With a filter, the places are counted within the shown class or the online characters.
    body.replaceChildren(...shown.map((entry) => {
      const row = document.createElement('tr');
      if (places) {
        const place = family === 'all' && !onlineOnly ? entry.rank : matching.indexOf(entry) + 1;
        if (place <= 3) row.className = `top top-${place}`;
        cell(row, place, 'rank');
      }
      const name = cell(row, '', 'name');
      const dot = document.createElement('span');
      dot.className = entry.online ? 'dot online' : 'dot';
      dot.title = t(entry.online ? 'Online now' : 'Offline');
      name.append(dot, entry.name);
      if (entry.legend) name.append(legendBadge());
      cell(row, classFamily ? Classes.familyName(entry.characterClass) : t(entry.characterClass), classColumn(current));
      for (const [, value] of columns) cell(row, value(entry), 'num');
      return row;
    }));
  }

  function showOnline(players, serverOnline) {
    onlineCount.textContent = serverOnline ? number(players) : '0';
    onlineLabel.textContent = serverOnline ? playerLabel(players) : t('server offline');
    onlineCount.parentElement.classList.toggle('offline', !serverOnline);
  }

  async function load(board) {
    if (!boards[board]) board = 'characters';
    current = board;
    tabs.forEach((tab) => tab.setAttribute('aria-selected', String(tab.dataset.board === board)));
    // The best characters are only the first 100, so the online ones have their own list.
    const source = board === 'characters' && onlineOnly ? 'online' : board;
    note.textContent = t(source === 'online' ? 'The characters which are online now, by resets, then level.' : boards[board].note);
    renderHead(board);
    const row = document.createElement('tr');
    cell(row, t('Loading…'), 'empty').colSpan = titles(board).length;
    body.replaceChildren(row);

    const id = ++request;
    try {
      const response = await fetch(`/api/rankings/${source}`, { cache: 'no-store' });
      const result = await response.json();
      if (id !== request) return; // another tab was chosen meanwhile
      if (!response.ok) throw new Error();
      entries = result.entries;
      showOnline(result.players, result.serverOnline);
      renderBody();
    } catch {
      if (id !== request) return;
      entries = [];
      const failed = document.createElement('tr');
      cell(failed, t('The ranking is not available right now.'), 'empty').colSpan = titles(board).length;
      body.replaceChildren(failed);
    }
  }

  // The hash is "#board", then the class family and "online" if they are chosen, e.g. #pvp-week/elf/online.
  const updateHash = () => history.replaceState(null, '', `#${current}${family === 'all' ? '' : '/' + family}${onlineOnly ? '/online' : ''}`);

  function setOnlineOnly(value) {
    onlineOnly = value;
    onlineButton.setAttribute('aria-pressed', String(value));
  }

  function fromHash() {
    const [board, ...filters] = location.hash.slice(1).split('/');
    const wanted = filters[0];
    setOnlineOnly(filters.includes('online'));
    family = Classes.isFamily(wanted) ? wanted : 'all';
    Classes.renderTabs(classTabs, family, (chosen) => {
      family = chosen;
      updateHash();
      if (current) renderBody();
    });
    load(board);
  }

  tabs.forEach((tab) => tab.addEventListener('click', () => {
    load(tab.dataset.board);
    updateHash();
  }));
  onlineButton.addEventListener('click', () => {
    setOnlineOnly(!onlineOnly);
    updateHash();
    if (current === 'characters') load(current);
    else renderBody();
  });
  search.addEventListener('input', () => { if (current) renderBody(); });
  window.addEventListener('hashchange', fromHash);

  fromHash();
})();
