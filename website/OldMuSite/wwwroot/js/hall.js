(() => {
  'use strict';
  const hall = document.querySelector('#heroes.hall');
  if (!hall) return;
  const lang = document.documentElement.lang;
  const labels = {
    en: ['Hall of Heroes','Weekly champions','Points','Wins','Losses','Title unclaimed','Waiting for results','Loading…'],
    ka: ['გმირთა დარბაზი','კვირის გმირები','ქულა','მოგება','წაგება','ტიტული თავისუფალია','შედეგები მიუწვდომელია','იტვირთება…'],
    ru: ['Зал героев','Герои недели','Очки','Победы','Поражения','Титул свободен','Результаты недоступны','Загрузка…'],
    es: ['Salón de los Héroes','Héroes de la semana','Puntos','Victorias','Derrotas','Título libre','Resultados no disponibles','Cargando…']
  };
  const [title, week, points, wins, losses, vacant, unavailable, loading] = labels[lang] || labels.en;
  hall.innerHTML = `<header><small>${week}</small><h3 id="hall-title">${title}</h3></header>
    <div class="hall-grid"></div>`;
  const grid = hall.querySelector('.hall-grid');
  const families = [['dk','Dark Knight'], ['dw','Dark Wizard'], ['elf','Fairy Elf'], ['mg','Magic Gladiator']];
  const cards = families.map(([id, name]) => {
    const card = document.createElement('article');
    card.className = 'champion ' + id;
    card.innerHTML = `<div class="hall-art"><img loading="lazy" alt="" src="/img/hero-${id}.webp?v=frost1" width="960" height="480"></div>
      <h4>${name}</h4><strong>${loading}</strong><small></small><dl></dl>`;
    grid.append(card);
    return {id, card};
  });

  function update({id, card}, entries) {
    const hero = entries?.find(row => OldMuClasses.family(row.characterClass) === id);
    card.classList.toggle('holder', !!hero);
    card.querySelector('strong').textContent = hero?.name || (entries ? vacant : unavailable);
    card.querySelector('small').textContent = hero?.guild || '';
    const table = card.querySelector('dl');
    table.replaceChildren();
    if (!hero) return;
    for (const [label, value] of [[points, hero.score], [wins, hero.wins], [losses, hero.losses]]) {
      const cell = document.createElement('div');
      const term = document.createElement('dt');
      const count = document.createElement('dd');
      term.textContent = label;
      count.textContent = value ?? '—';
      cell.append(term, count);
      table.append(cell);
    }
  }

  let pending = false;
  async function refresh() {
    if (pending || document.hidden) return;
    pending = true;
    let entries;
    try {
      const response = await fetch('/api/rankings/heroes', {cache:'no-store', signal:AbortSignal.timeout(18000)});
      if (response.ok) entries = (await response.json()).entries;
    } catch { /* Display unavailable separately from vacant titles. */ }
    pending = false;
    cards.forEach(card => update(card, Array.isArray(entries) ? entries : null));
  }
  refresh();
  setInterval(refresh, 60000);
  document.addEventListener('visibilitychange', refresh);
})();
