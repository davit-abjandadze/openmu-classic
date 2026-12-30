'use strict';

// The class families of the server and the short names of their classes, used by the class
// filters of the rankings. Classes of other families (left in the test data) only show under "All".
window.OldMuClasses = (() => {
  const { t } = window.OldMuLocale;
  const classes = {
    'Dark Wizard': ['dw', 'DW'], 'Soul Master': ['dw', 'SM'], 'Grand Master': ['dw', 'GM'],
    'Dark Knight': ['dk', 'DK'], 'Blade Knight': ['dk', 'BK'], 'Blade Master': ['dk', 'BM'],
    'Fairy Elf': ['elf', 'FE'], 'Muse Elf': ['elf', 'ME'], 'High Elf': ['elf', 'HE'],
    'Magic Gladiator': ['mg', 'MG'], 'Duel Master': ['mg', 'DM'],
  };

  const families = [
    ['all', 'All'], ['dw', 'Dark Wizard'], ['dk', 'Dark Knight'], ['elf', 'Fairy Elf'], ['mg', 'Magic Gladiator'],
  ];

  const family = (name) => (classes[name] || [null])[0];

  // The Olympiad counts all promotions of a class together and reports the last one, which nobody has here.
  // So its boards show the name of the family: "Dark Knight" instead of "Blade Master".
  const familyName = (name) => t((families.find(([key]) => key === family(name)) || [null, name])[1]);

  // Short name for the table: the known abbreviation, or the initials of an unknown class.
  const short = (name) => (classes[name] || [null, (name || '').split(' ').map((w) => w[0]).join('')])[1];

  const matches = (name, filter) => filter === 'all' || family(name) === filter;

  // Builds the filter buttons into the container and calls onChange with the chosen family.
  function renderTabs(container, selected, onChange) {
    container.replaceChildren(...families.map(([key, label]) => {
      const button = document.createElement('button');
      button.type = 'button';
      button.textContent = t(label);
      button.dataset.family = key;
      button.setAttribute('aria-pressed', String(key === selected));
      button.addEventListener('click', () => {
        container.querySelectorAll('button').forEach((b) => b.setAttribute('aria-pressed', String(b === button)));
        onChange(key);
      });
      return button;
    }));
  }

  const isFamily = (key) => families.some(([k]) => k === key);

  // The names of the first classes, which a new character can have, without the own one.
  const otherClasses = (name) => families.filter(([key]) => key !== 'all' && key !== family(name)).map(([, label]) => label);

  return { family, familyName, otherClasses, short, matches, renderTabs, isFamily };
})();
