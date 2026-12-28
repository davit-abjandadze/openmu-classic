(() => {
  'use strict';
  const board = document.querySelector('[data-boss-board]');
  if (!board) return;
  const strings = {
    en: ['World bosses', 'Server', 'Alive', 'Slain', 'Respawns in', 'Checking…', 'Boss status unavailable', 'Loading…'],
    ka: ['ბოსები', 'სერვერი', 'ცოცხალი', 'მოკლული', 'დაბრუნებამდე', 'მოწმდება…', 'ბოსების სტატუსი დროებით მიუწვდომელია', 'იტვირთება…'],
    ru: ['Боссы мира', 'Сервер', 'Жив', 'Убит', 'До появления', 'Проверка…', 'Статус боссов временно недоступен', 'Загрузка…'],
    es: ['Jefes', 'Servidor', 'Vivo', 'Muerto', 'Reaparece en', 'Comprobando…', 'El estado de los jefes no está disponible', 'Cargando…']
  };
  // The names of the servers in the server list of the game client.
  const serverNames = { 0: 'Goddard', 1: 'Goddard – VIP' };
  const [title, server, alive, dead, respawn, checking, offline, loading] =
    strings[document.documentElement.lang] || strings.en;

  // Each crest is a single silhouette with cut-outs for the eyes and armour.
  const crests = {
    hydra: 'M16 1l5 5-3 5v9l5-4-2-5 4-5 6 5-6 1 2 5-8 7-3 7-3-7-8-7 2-5-6-1 6-5 4 5-2 5 5 4v-9l-3-5z M13 6l3 3 3-3z',
    balrog: 'M2 1l6 8 5-2 3-5 3 5 5 2 6-8-1 11-5 4 4 7-6-2-6 10-6-10-6 2 4-7-5-4z M8 13l5 6 2-3z M24 13l-5 6-2-3z M14 23l2 4 2-4z',
    zaikan: 'M16 1l4 8 9-6-4 11 5 2-6 3 1 6-9 6-9-6 1-6-6-3 5-2L3 3l9 6z M8 14l7 5 1 8 1-8 7-5-8 2z M16 8l-2 4 2 2 2-2z',
    knight: 'M16 1l9 5 4 10-4-2-1 12-6 5 1-11 5-4-8 2-8-2 5 4 1 11-6-5-1-12-4 2 4-10z M16 4l-2 9 2 3 2-3z',
    phoenix: 'M1 2l11 8 4 7 1-8 5-3-2 5 11-9-4 11-6 3 7-1-7 6-3-1 5 9-7-5-7 5 5-9-3 1-7-6 7 1-6-3z',
    maine: 'M16 1l6 5 7-3-2 9 4 7-6-2 2 8-6-3-5 9-5-9-6 3 2-8-6 2 4-7-2-9 7 3z M8 10l4 6 3-1z M24 10l-4 6-3-1z M12 19l4 5 4-5z',
    crown: 'M2 6l8 8 6-12 6 12 8-8-4 17H6z M7 25h18v3H7z M16 11l-3 5 3 4 3-4z'
  };
  function crest(name) {
    const key = Object.keys(crests).find(k => name.toLowerCase().includes(k)) || 'crown';
    return '<svg aria-hidden="true" class="crest ' + key + '" viewBox="0 0 32 32"><path fill-rule="evenodd" d="' + crests[key] + '"/></svg>';
  }
  const [collapse, expand] = ({
    ka: ['ბოსების პანელის ჩაკეცვა', 'ბოსების პანელის გახსნა'],
    ru: ['Свернуть панель боссов', 'Развернуть панель боссов'],
    es: ['Plegar el panel de jefes', 'Desplegar el panel de jefes']
  })[document.documentElement.lang] || ['Collapse boss panel', 'Expand boss panel'];
  board.innerHTML = '<div class="boss-head"><h2>' + crest('crown') + title +
    '</h2><select></select><button type="button" aria-controls="boss-list boss-summary" aria-expanded="true"></button></div>' +
    '<ul id="boss-list"></ul><p id="boss-summary" role="status"></p>';
  const toggle = board.querySelector('button');
  const slot = document.createElement('div');
  slot.className = 'boss-slot';
  board.replaceWith(slot);
  slot.append(board);
  board.setAttribute('aria-label', title);

  // Open in its slot, folded while pinned so it doesn't cover the page below.
  // A click changes only the current place, and that choice stays until the page is left.
  const open = { slot: true, pinned: false };
  const place = () => board.classList.contains('pinned') ? 'pinned' : 'slot';
  function fold() {
    const closed = !open[place()];
    board.classList.toggle('collapsed', closed);
    toggle.setAttribute('aria-expanded', String(!closed));
    toggle.title = closed ? expand : collapse;
    toggle.setAttribute('aria-label', toggle.title);
  }
  toggle.addEventListener('click', () => {
    open[place()] = !open[place()];
    fold();
  });
  fold();

  // The hero clips its children. Move the panel outside it while pinned, keeping
  // the original slot in place so the countdown and page never jump on scroll.
  function pin() {
    const pinned = slot.getBoundingClientRect().top <= 76;
    if (pinned === board.classList.contains('pinned')) return;
    board.classList.toggle('pinned', pinned);
    fold();
    const parent = pinned ? document.body : slot;
    if (parent.moveBefore) parent.moveBefore(board, null);
    else parent.append(board);
  }
  window.addEventListener('scroll', pin, { passive: true });
  window.addEventListener('resize', pin);
  window.addEventListener('load', pin);
  const select = board.querySelector('select');
  const list = board.querySelector('ul');
  const summary = board.querySelector('p');
  select.setAttribute('aria-label', server);
  select.hidden = true;
  summary.textContent = loading;
  board.hidden = false;
  pin();
  let channels = [], offset = 0, deadlines = [], lastView, busy = false;
  const clock = () => Date.now() + offset;
  const pad = n => String(n).padStart(2, '0');
  function tick() {
    for (const [label, at] of deadlines) {
      const t = Math.ceil((at - clock()) / 1000);
      label.textContent = t > 0 ? [Math.floor(t / 3600), Math.floor(t / 60) % 60, t % 60].map(pad).join(':') : checking;
    }
  }
  function render() {
    const current = channels.find(c => String(c.channel) === select.value);
    const bosses = current?.bosses || [];
    const view = JSON.stringify([select.value, bosses]);
    if (lastView === view) return;
    lastView = view;
    deadlines = [];
    list.replaceChildren();
    if (!bosses.length) {
      summary.textContent = offline;
      return;
    }
    const count = bosses.filter(b => b.alive).length;
    summary.innerHTML = '<span>' + alive + ' <b>' + count + '</b></span><i></i><span>' + dead +
      ' <b>' + (bosses.length - count) + '</b></span>';
    // Multiple Hydras can share a map. Keep separate timers for individual kills.
    const rows = [];
    for (const boss of bosses) {
      const group = boss.alive && rows.find(b => b.alive && b.name === boss.name && b.map === boss.map);
      if (group) group.quantity++;
      else rows.push({ ...boss, quantity: 1 });
    }
    for (const boss of rows) {
      const row = document.createElement('li');
      row.className = boss.alive ? 'living' : 'fallen';
      row.innerHTML = crest(boss.name) + '<div><strong></strong><small></small></div><span></span>';
      row.querySelector('strong').textContent = boss.name + (boss.quantity > 1 ? ' ×' + boss.quantity : '');
      row.querySelector('small').textContent = boss.map;
      const state = row.querySelector('span');
      if (boss.alive) {
        state.textContent = alive;
      } else {
        const time = document.createElement('b');
        state.append(dead, time);
        time.title = respawn;
        deadlines.push([time, boss.respawn]);
      }
      list.append(row);
    }
    tick();
  }
  function refreshChannels(data) {
    const previous = select.value;
    channels = data;
    if (Array.from(select.options, o => o.value).join(',') !== channels.map(c => c.channel).join(',')) {
      select.replaceChildren(...channels.map(c => new Option(serverNames[c.channel] ?? server + ' ' + c.channel, c.channel)));
      if (channels.some(c => String(c.channel) === previous)) select.value = previous;
      select.hidden = !channels.length;
    }
    render();
  }
  async function update() {
    if (busy || document.hidden) return;
    busy = true;
    try {
      const response = await fetch('/api/bosses', { cache: 'no-store', signal: AbortSignal.timeout(6000) });
      if (!response.ok) throw new Error();
      const data = await response.json();
      offset = data.now - Date.now();
      refreshChannels(data.channels);
    } catch {
      refreshChannels([]);
    } finally {
      busy = false;
    }
  }
  select.addEventListener('change', render);
  document.addEventListener('visibilitychange', update);
  setInterval(tick, 1000);
  setInterval(update, 6000);
  update();
})();
