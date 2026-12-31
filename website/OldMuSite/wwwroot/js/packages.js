'use strict';

// What the donation page (Mu Coins) and the shop of the account page (services) share: names, pictures and prices.
window.OldMuPackages = (() => {
  const { language, georgian, georgianDate, pick, t } = window.OldMuLocale;
  const locale = { en: 'en-US', ru: 'ru-RU', ka: 'ka-GE', es: 'es-ES' }[language];
  const number = (value) => new Intl.NumberFormat(locale).format(value);

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  // The name of the coins stays the same in all languages and in the plural.
  const coins = (count) => `${number(count)}\u00a0Mu\u00a0Coin`;

  // Whole amounts have no decimals. Browsers show the lari as "GEL", so its sign is added here.
  function money(amount, currency) {
    if (currency === 'MUC') return coins(amount);
    const digits = { minimumFractionDigits: Number.isInteger(amount) ? 0 : 2, maximumFractionDigits: 2 };
    return currency === 'GEL'
      ? `${new Intl.NumberFormat(locale, digits).format(amount)}\u00a0₾`
      : new Intl.NumberFormat(locale, { style: 'currency', currency, currencyDisplay: 'narrowSymbol', ...digits }).format(amount);
  }

  const days = (count) => pick({
    en: `${count} ${count === 1 ? 'day' : 'days'}`,
    ru: `${count} ${{ one: 'день', few: 'дня', many: 'дней', other: 'дня' }[new Intl.PluralRules('ru-RU').select(count)]}`,
    ka: `${count} დღე`,
    es: `${count} ${count === 1 ? 'día' : 'días'}`,
  });
  // One Magic Backpack unlocks one inventory extension of four rows.
  const backpacks = (count) => count === 1 ? t('Magic Backpack') : `${t('Magic Backpack')} ×${count}`;

  function picture(src) {
    const img = element('img', 'choice-img');
    img.src = src;
    img.alt = '';
    img.width = 192;
    img.height = 174;
    return img;
  }

  const coinPicture = () => picture('/img/mu-coin-frost.png');

  // A service has the mark of a name change, an order has the new name itself.
  const isNameChange = (item) => !!(item.nameChange || item.newName);
  const isClassChange = (item) => !!(item.classChange || item.newClass);

  // A service (or an order, which has the same fields) gives Magic Backpacks, a larger vault, another name or class, or the VIP and Legend status, also both together.
  function pictures(item) {
    const box = element('span', 'choice-pictures');
    const add = (kind) => box.append(picture(`/img/frost-${kind}.png`));
    if (item.coins) box.append(coinPicture());
    else if (isNameChange(item)) add('rename');
    else if (isClassChange(item)) add('class');
    else if (item.backpacks) add('backpack');
    else if (item.vaultExpansion) add('vault');
    else {
      if (item.vipDays) add(item.vipDays >= 30 ? 'gold' : item.vipDays >= 14 ? 'silver' : 'bronze');
      if (item.legendDays) add('legend');
    }
    return box;
  }

  function name(item) {
    if (item.method === 'correction') return t('Correction by an admin');
    if (item.coins) return coins(item.coins);
    if (isNameChange(item)) return t('Name change');
    if (isClassChange(item)) return t('Class change');
    if (item.backpacks) return backpacks(item.backpacks);
    if (item.vaultExpansion) return t('Vault expansion');
    if (item.vipDays === item.legendDays) return `VIP + Legend · ${days(item.vipDays)}`;
    return [item.vipDays && `VIP · ${days(item.vipDays)}`, item.legendDays && `Legend · ${days(item.legendDays)}`].filter(Boolean).join(' + ');
  }

  // The kinds of services, which have their own colors and sections.
  const kind = (item) => isNameChange(item) ? 'name' : isClassChange(item) ? 'class' : item.backpacks ? 'backpack' : item.vaultExpansion ? 'vault' : item.vipDays && item.legendDays ? 'both' : item.legendDays ? 'legend' : 'vip';

  function choice(field, value, checked, parts) {
    const label = element('label', 'choice');
    const input = element('input');
    input.type = 'radio';
    input.name = field;
    input.value = value;
    input.checked = checked;
    label.append(input, ...parts);
    return label;
  }

  const date = (value) => georgian
    ? georgianDate(value, { time: true })
    : new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));

  function statusLine(kind, text, spinning) {
    const line = element('div', `order-status ${kind}`);
    if (spinning) line.append(element('span', 'spinner'));
    line.append(element('span', '', text));
    return line;
  }

  // What the player gets told about an order after its payment.
  function progress(order) {
    if (order.status === 'paid' && order.method === 'muCoin') {
      return statusLine('', t(order.waitingForLogout
        ? 'Bought! You are still in the game: leave it (close the game or go back to the server selection) and you get it within a few seconds. Then log in again.'
        : 'Bought! You get it in a moment…'), true);
    }

    if (order.status === 'paid') {
      return statusLine('', t(order.waitingForLogout
        ? 'Payment received. You are still in the game: leave it (close the game or go back to the server selection) and wait here a few seconds until it says Done. Then log in again.'
        : order.backpacks ? 'Payment received. The Magic Backpack is being given…' : 'Payment received. The reward is being given…'), true);
    }

    if (order.status === 'cancelled') {
      if (order.method !== 'muCoin') return statusLine('bad', t('This order was cancelled.'));
      return statusLine('bad', t(order.nameTaken
        ? 'The name {name} can\'t be used anymore, so nothing was changed. Your Mu Coins are back on the balance; choose another name.'
        : order.wearsEquipment
        ? 'The character wears equipment which the new class can\'t wear, so nothing was changed. Your Mu Coins are back on the balance: put the equipment into the inventory or the vault, leave the game and buy again.'
        : 'This couldn\'t be given. Your Mu Coins are back on the balance.').replace('{name}', () => order.newName));
    }

    if (order.status !== 'delivered') return statusLine('bad', t('We are checking this order. If it takes long, contact us with the order code.'));
    if (order.method === 'correction') return statusLine('done', name(order));

    const done = () => {
      if (order.coins) return t('Done! {coins} are on the balance of the account {account}.').replace('{coins}', coins(order.coins)).replace('{account}', () => order.account);
      if (order.backpacks) return t("Done! The inventory of {character} is larger now: it's no item, the new rows are already open. In the game, press K (or the expand button of the inventory) to see them; if you were in the game, select the character again first.").replace('{character}', order.character);
      if (order.vaultExpansion) return t("Done! The vault of your account has a second page now: 120 more cells for all characters. Log in to the game and open the vault; the + button (or the key H) shows the second page.");
      if (order.newName) return t('Done! {character} is called {name} now.').replace('{character}', order.character).replace('{name}', order.newName);
      if (order.newClass) return t('Done! {character} is now: {class}. Spend the stat points in the game.').replace('{character}', order.character).replace('{class}', t(order.newClass));
      const until = (status, end) => end ? `${status} ${t('until {date}').replace('{date}', date(end))}` : status;
      const given = [order.vipDays && until('VIP', order.vipUntilUtc), order.legendDays && until('Legend', order.legendUntilUtc)].filter(Boolean).join(', ');
      return t('Done! The account of {character} has: {status}.').replace('{character}', order.character).replace('{status}', given);
    };
    return statusLine('done', `✓ ${done()} ${t('Thank you for your support!')}`);
  }

  return { choice, coins, days, element, kind, money, name, pictures, progress, statusLine };
})();
