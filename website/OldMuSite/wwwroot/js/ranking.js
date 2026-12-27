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
    guilds: {
      note: 'All guilds by score, then by number of members. A guild scores in guild wars and in the Castle Siege.',
      guilds: true, // not characters: no classes, and the dot shows if the guild master is online
      columns: [['Members', (e) => number(e.members)], ['Score', (e) => number(e.score)]],
      empty: 'There is no guild yet.',
    },
  };

  const Classes = window.OldMuClasses;
  const classTabs = document.querySelector('[data-class-tabs]');
  let current = null;
  const onlineButton = document.querySelector('[data-online-only]');
  const characterSearchText = search.placeholder;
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

  // The emblem of a guild: 8x8 pixels of 16 colors, two pixels per byte, the left one in the high half. 0 is transparent.
  const emblemColors = ['', '#000000', '#8c8a8d', '#ffffff', '#fe0000', '#ff8a00', '#ffff00', '#8cff01',
    '#00ff00', '#01ff8d', '#00ffff', '#008aff', '#0000fe', '#8c00ff', '#ff00fe', '#ff008c'];
  function emblem(logo) {
    const canvas = document.createElement('canvas');
    canvas.className = 'guild-emblem';
    canvas.width = 8;
    canvas.height = 8;
    canvas.setAttribute('aria-hidden', 'true');
    const context = canvas.getContext('2d');
    [...atob(logo || '')].slice(0, 32).forEach((char, i) => {
      const pair = char.charCodeAt(0);
      [pair >> 4, pair & 15].forEach((color, side) => {
        if (!color) return;
        context.fillStyle = emblemColors[color];
        context.fillRect((i % 4) * 2 + side, Math.floor(i / 4), 1, 1);
      });
    });
    return canvas;
  }

  function onlineDot(online) {
    const dot = document.createElement('span');
    dot.className = online ? 'dot online' : 'dot';
    dot.title = t(online ? 'Online now' : 'Offline');
    return dot;
  }

  const titles = (board) => [
    ...(boards[board].places === false ? [] : ['#']),
    ...(boards[board].guilds ? ['Guild', 'Guild master'] : ['Character', 'Class']),
    ...boards[board].columns.map((c) => c[0]),
  ];

  // Phones have only room for the class if there is nothing else to show.
  const classColumn = (board) => boards[board].columns.length === 0 ? 'class wide' : 'class';

  function renderHead(board) {
    const row = document.createElement('tr');
    for (const title of titles(board)) {
      const th = document.createElement('th');
      if (title === 'Class') th.className = classColumn(board);
      if (title === 'Guild master') th.className = 'master';
      th.textContent = t(title);
      row.append(th);
    }
    head.replaceChildren(row);
  }

  function emptyText(filter) {
    if (boards[current].guilds) return filter ? 'No guild found.' : boards[current].empty;
    if (filter || family !== 'all') return 'No character found.';
    return onlineOnly ? 'None of these characters is online now.' : boards[current].empty || 'Nobody is ranked here yet.';
  }

  function showRows(rows, filter) {
    if (rows.length === 0) {
      const row = document.createElement('tr');
      const td = cell(row, t(emptyText(filter)), 'empty');
      td.colSpan = titles(current).length;
      rows = [row];
    }
    body.replaceChildren(...rows);
  }

  function renderGuilds() {
    const filter = search.value.trim().toLowerCase();
    const shown = entries.filter((e) => [e.name, e.master, e.alliance].some((text) => text?.toLowerCase().includes(filter)));
    showRows(shown.map((entry) => {
      const row = document.createElement('tr');
      if (entry.rank <= 3) row.className = `top top-${entry.rank}`;
      cell(row, entry.rank, 'rank');
      const name = cell(row, '', 'name guild');
      name.append(emblem(entry.logo), entry.name);
      const master = cell(row, '', 'master');
      if (entry.master) {
        master.append(onlineDot(entry.online), entry.master);
        // Phones have no room for the column of the masters, so they stand below the guilds.
        const below = document.createElement('small');
        below.className = 'phone-master';
        below.append(onlineDot(entry.online), entry.master);
        name.append(below);
      }
      if (entry.alliance) {
        const alliance = document.createElement('small');
        alliance.textContent = `${t('Alliance')}: ${entry.alliance}`;
        name.append(alliance);
      }
      for (const [, value] of boards.guilds.columns) cell(row, value(entry), 'num');
      return row;
    }), filter);
  }

  function renderBody() {
    if (boards[current].guilds) {
      renderGuilds();
      return;
    }

    const { columns, places = true, classFamily } = boards[current];
    const filter = search.value.trim().toLowerCase();
    const matching = entries.filter((e) => Classes.matches(e.characterClass, family) && (!onlineOnly || e.online));
    const shown = matching.filter((e) => !filter || e.name.toLowerCase().includes(filter));

    // With a filter, the places are counted within the shown class or the online characters.
    showRows(shown.map((entry) => {
      const row = document.createElement('tr');
      if (places) {
        const place = family === 'all' && !onlineOnly ? entry.rank : matching.indexOf(entry) + 1;
        if (place <= 3) row.className = `top top-${place}`;
        cell(row, place, 'rank');
      }
      const name = cell(row, '', 'name');
      name.append(onlineDot(entry.online), entry.name);
      if (entry.legend) name.append(legendBadge());
      cell(row, classFamily ? Classes.familyName(entry.characterClass) : t(entry.characterClass), classColumn(current));
      for (const [, value] of columns) cell(row, value(entry), 'num');
      return row;
    }), filter);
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
    classTabs.parentElement.hidden = !!boards[board].guilds;
    search.placeholder = boards[board].guilds ? t('Find a guild…') : characterSearchText;
    search.setAttribute('aria-label', search.placeholder.replace('…', ''));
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
  const updateHash = () => history.replaceState(null, '', boards[current].guilds ? `#${current}` : `#${current}${family === 'all' ? '' : '/' + family}${onlineOnly ? '/online' : ''}`);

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
