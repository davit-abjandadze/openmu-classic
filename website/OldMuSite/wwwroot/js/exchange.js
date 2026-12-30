'use strict';

// The item exchange page: the settings, the items you can get (filtered by tier, class and kind) and the
// items you can give in per tier, all from the current configuration of the server.
// An item of a tier is exchanged only for excellent items of the drop levels of that tier; a tier of a Box of Kundun
// takes the items of this and of higher boxes instead, and for a weapon only weapons.
(() => {
  const Classes = window.OldMuClasses;
  const { pick, t, number } = window.OldMuLocale;
  const grid = document.querySelector('[data-targets]');
  const inputs = document.querySelector('[data-inputs]');
  const message = document.querySelector('[data-message]');

  // Item groups of the game.
  const groups = {
    0: 'Sword', 1: 'Axe', 2: 'Mace', 3: 'Spear', 4: 'Bow', 5: 'Staff', 6: 'Shield',
    7: 'Helm', 8: 'Armor', 9: 'Pants', 10: 'Gloves', 11: 'Boots',
  };
  const categories = [
    ['all', 'All', () => true],
    ['weapon', 'Weapons', (g) => g <= 5],
    ['shield', 'Shields', (g) => g === 6],
    ['helm', 'Helms', (g) => g === 7],
    ['armor', 'Armors', (g) => g === 8],
    ['pants', 'Pants', (g) => g === 9],
    ['gloves', 'Gloves', (g) => g === 10],
    ['boots', 'Boots', (g) => g === 11],
  ];
  const familyNames = { dw: 'DW', dk: 'DK', elf: 'Elf', mg: 'MG' };

  let requiredItems = 3;
  let tiers = [];
  let targets = [];
  let tier = 'all';
  let family = 'all';
  let category = 'all';

  const families = (item) => [...new Set(item.classes.map(Classes.family).filter(Boolean))];
  const statName = (designation) => (designation || '').replace(/^Total /, '');

  function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  // The level of the Box of Kundun; the others are low, middle and high when there are three of them, otherwise numbered.
  function tierName(index) {
    const box = tiers[index].boxOfKundunLevel;
    if (box) return `Kundun +${box}`;
    const names = tiers.filter((entry) => !entry.boxOfKundunLevel).length === 3 ? ['Low items', 'Middle items', 'High items'] : null;
    return names ? t(names[index]) : `${t('Tier')} ${index + 1}`;
  }

  // The picture of an item, named by its group and number; the frame stays empty when there is none.
  function itemPicture(item) {
    const frame = el('div', 'item-picture');
    const img = el('img');
    img.src = `/img/items/${item.group}-${item.number}.webp?v=1`;
    img.alt = '';
    img.loading = 'lazy';
    img.decoding = 'async';
    img.addEventListener('error', () => img.remove());
    frame.append(img);
    return frame;
  }

  // What a tier takes: "drop level 44+" or "Kundun +4 or higher".
  function inputText(entry) {
    const box = entry.boxOfKundunLevel;
    if (!box) return `${t('drop level')} ${entry.dropLevels.replace('-', '–')}`;
    const higher = tiers.some((other) => other.boxOfKundunLevel > box);
    return higher ? pick({ en: `Kundun +${box} or higher`, ru: `Kundun +${box} или выше`, ka: `Kundun +${box} ან მეტი`, es: `Kundun +${box} o superior` }) : `Kundun +${box}`;
  }

  const boxWeapon = (item) => tiers[item.tier].boxOfKundunLevel && item.group <= 5;

  function renderTargets() {
    const filter = categories.find(([key]) => key === category)[2];
    const shown = targets.filter((t) => (tier === 'all' || t.tier === tier) && filter(t.group) && (family === 'all' || families(t).includes(family)));
    if (shown.length === 0) {
      grid.replaceChildren(el('p', 'empty', t('No item for this choice.')));
      return;
    }

    grid.replaceChildren(...shown.map((item) => {
      const card = el('article', 'item-card');
      const head = el('div', 'item-head');
      head.append(el('span', 'item-kind', t(groups[item.group] || 'Item')), el('span', 'item-size', `${item.width}×${item.height}`));
      card.append(head, itemPicture(item), el('h3', '', item.name));
      const cost = el('div', 'item-cost');
      cost.append(el('span', '', `${t('Give in')}: ${requiredItems} × Excellent${boxWeapon(item) ? ` ${pick({ en: 'weapon', ru: '(оружие)', ka: 'იარაღი', es: '(arma)' })}` : ''}`), el('b', '', inputText(tiers[item.tier])));
      card.append(cost);

      const badges = el('div', 'item-classes');
      for (const f of families(item)) badges.append(el('span', `badge badge-${f}`, familyNames[f]));
      card.append(badges);

      const reqs = el('ul', 'item-reqs');
      const order = ['Level', 'Strength', 'Agility', 'Vitality', 'Energy', 'Leadership'];
      const sorted = [...item.requirements].sort((a, b) => order.indexOf(statName(a.attribute)) - order.indexOf(statName(b.attribute)));
      for (const r of sorted) {
        const li = el('li');
        li.append(el('span', '', t(statName(r.attribute))), el('b', '', number(r.value)));
        reqs.append(li);
      }
      if (item.requirements.length) {
        card.append(el('div', 'item-label', t('Requires (excellent +0)')), reqs);
      }

      const command = `/exchange ${item.name}`;
      const cmd = el('button', 'item-cmd', command);
      cmd.type = 'button';
      cmd.title = t('Copy the command');
      cmd.addEventListener('click', async () => {
        try {
          await navigator.clipboard.writeText(command);
          cmd.textContent = t('Copied!');
          setTimeout(() => { cmd.textContent = command; }, 1200);
        } catch {
          // Clipboard needs HTTPS; the command is visible anyway.
        }
      });
      card.append(cmd);
      return card;
    }));
  }

  function renderInputs() {
    const shown = tiers.map((entry, index) => ({ entry, index })).filter(({ index }) => tier === 'all' || index === tier);
    inputs.replaceChildren(...shown.map(({ entry, index }) => {
      const section = el('section', 'input-tier');
      const heading = el('h3', '', entry.boxOfKundunLevel ? inputText(entry) : `${tierName(index)} – ${inputText(entry)}`);
      const groupsOfTier = el('div', 'inputs-grid');
      groupsOfTier.append(...renderInputGroups(entry.inputs));
      section.append(heading);
      if (entry.boxOfKundunLevel) {
        section.append(el('p', 'inputs-lead', pick({ en: 'For a weapon only weapons count.', ru: 'За оружие принимается только оружие.', ka: 'იარაღზე მხოლოდ იარაღი ითვლება.', es: 'Para un arma solo cuentan armas.' })));
      }
      section.append(groupsOfTier);
      return section;
    }));
  }

  function renderInputGroups(items) {
    const byGroup = new Map();
    for (const item of items) {
      const name = groups[item.group];
      if (!name) continue;
      if (!byGroup.has(name)) byGroup.set(name, []);
      byGroup.get(name).push(item);
    }
    return [...byGroup].map(([name, list]) => {
      const box = el('details', 'input-group');
      const summary = el('summary', '', t(name.endsWith('s') ? name : name + 's'));
      summary.append(el('span', 'count', list.length));
      box.append(summary);
      const ul = el('ul');
      for (const item of list) {
        const li = el('li');
        const level = pick({ en: `drop level ${item.dropLevel}`, ru: `уровень выпадения ${item.dropLevel}`, ka: `დროპის დონე ${item.dropLevel}`, es: `nivel de drop ${item.dropLevel}` });
        li.append(el('span', '', item.name), el('small', '', level));
        ul.append(li);
      }
      box.append(ul);
      return box;
    });
  }

  function renderTierTabs() {
    const container = document.querySelector('[data-tier-tabs]');
    const entries = [['all', t('All'), ''], ...tiers.map((entry, index) => [index, tierName(index), entry.boxOfKundunLevel ? pick({ en: 'box items', ru: 'из бокса', ka: 'ბოქსის ნივთები', es: 'ítems de la caja' }) : inputText(entry)])];
    container.replaceChildren(...entries.map(([key, label, levels]) => {
      const button = el('button', '', label);
      if (levels) button.append(el('small', '', levels));
      button.type = 'button';
      button.setAttribute('aria-pressed', String(key === tier));
      button.addEventListener('click', () => {
        tier = key;
        container.querySelectorAll('button').forEach((b) => b.setAttribute('aria-pressed', String(b === button)));
        renderTargets();
        renderInputs();
      });
      return button;
    }));
  }

  function renderCategoryTabs() {
    const container = document.querySelector('[data-category-tabs]');
    container.replaceChildren(...categories.map(([key, label]) => {
      const button = el('button', '', t(label));
      button.type = 'button';
      button.setAttribute('aria-pressed', String(key === category));
      button.addEventListener('click', () => {
        category = key;
        container.querySelectorAll('button').forEach((b) => b.setAttribute('aria-pressed', String(b === button)));
        renderTargets();
      });
      return button;
    }));
  }

  async function load() {
    try {
      const response = await fetch('/api/guide/exchange');
      const exchange = await response.json();
      if (!response.ok) throw new Error();
      const values = { ...exchange, maximumOption: exchange.maximumOptionLevel * 4 };
      document.querySelectorAll('[data-x]').forEach((node) => {
        if (values[node.dataset.x] !== undefined) node.textContent = values[node.dataset.x];
      });
      if (!exchange.active) {
        message.textContent = t('The item exchange is switched off at the moment.');
        message.hidden = false;
      }
      requiredItems = exchange.requiredItems;
      tiers = exchange.tiers;
      // The high items are shown first.
      tier = tiers.length > 0 ? tiers.length - 1 : 'all';
      targets = tiers.flatMap((entry, index) => entry.targets.map((target) => ({ ...target, tier: index })));
      renderTierTabs();
      renderTargets();
      renderInputs();
    } catch {
      grid.replaceChildren(el('p', 'empty', t('The list is not available right now.')));
    }
  }

  Classes.renderTabs(document.querySelector('[data-class-tabs]'), family, (chosen) => {
    family = chosen;
    renderTargets();
  });
  renderCategoryTabs();
  load();
})();
