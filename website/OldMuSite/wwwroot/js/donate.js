'use strict';

// The donation page: the donor chooses a character, a payment method and a package, and gets an order.
// A bank transfer or a PayPal payment shows the account and the code for its purpose; a crypto payment
// opens the CryptoBot or the invoice page of NOWPayments. The order is kept in the address (?order=...), so a reload or a
// later visit shows its state.
(() => {
  const { language, georgian, georgianDate, pick, t } = window.OldMuLocale;
  const form = document.getElementById('donate-form');
  const message = form.querySelector('[data-message]');
  const submit = form.querySelector('[data-submit]');
  const methodsBox = form.querySelector('[data-methods]');
  const packagesBox = form.querySelector('[data-packages]');
  const bar = document.querySelector('[data-bar]');
  const details = document.querySelector('[data-details]');
  const orderBox = document.querySelector('[data-order]');
  const empty = document.querySelector('[data-empty]');
  const locale = { en: 'en-US', ru: 'ru-RU', ka: 'ka-GE' }[language];
  let options = null;
  let pollTimer = null;

  // The logos are pictures of /img/pay; those of NOWPayments are the coins which its text names.
  const methodInfo = {
    payPal: { title: 'PayPal', text: 'In USD. We check it by hand, usually within 24 hours.', logos: ['paypal'] },
    nowPayments: { title: 'Crypto (any wallet)', text: 'USDT, USDC, BTC, ETH, LTC and more. Confirmed automatically.', logos: ['usdc', 'usdt', 'btc', 'eth', 'ltc'] },
    cryptoBot: { title: 'Crypto (Telegram)', text: 'USDT, TON, BTC and more through @CryptoBot. Confirmed automatically.', logos: ['telegram'] },
    bog: { title: 'Georgian bank transfer', text: 'In GEL. We check it by hand, usually within 24 hours.', logos: ['bog'] },
  };
  const logoNames = { usdc: 'USDC', usdt: 'USDT', btc: 'Bitcoin', eth: 'Ethereum', ltc: 'Litecoin', telegram: 'Telegram', bog: 'Bank of Georgia', paypal: 'PayPal' };
  const currencyOf = { nowPayments: 'USD', cryptoBot: 'USD', payPal: 'USD', bog: 'GEL' };
  // Telegram's CryptoBot is common in Russia, a bank transfer in Georgia; elsewhere PayPal is,
  // so each page shows its usual one first.
  const methodOrder = pick({
    en: ['payPal', 'nowPayments', 'cryptoBot', 'bog'],
    ru: ['cryptoBot', 'nowPayments', 'payPal', 'bog'],
    ka: ['bog', 'payPal', 'nowPayments', 'cryptoBot'],
  });

  // Whole amounts have no decimals. Browsers show the lari as "GEL", so its sign is added here.
  function money(amount, currency) {
    const minimumFractionDigits = Number.isInteger(amount) ? 0 : 2;
    return currency === 'GEL'
      ? `${new Intl.NumberFormat(locale, { minimumFractionDigits, maximumFractionDigits: 2 }).format(amount)}\u00a0₾`
      : new Intl.NumberFormat(locale, { style: 'currency', currency, currencyDisplay: 'narrowSymbol', minimumFractionDigits, maximumFractionDigits: 2 }).format(amount);
  }

  const days = (count) => pick({
    en: `${count} ${count === 1 ? 'day' : 'days'}`,
    ru: `${count} ${{ one: 'день', few: 'дня', many: 'дней', other: 'дня' }[new Intl.PluralRules('ru-RU').select(count)]}`,
    ka: `${count} დღე`,
  });
  // One Magic Backpack unlocks one inventory extension of four rows.
  const backpacks = (count) => count === 1 ? t('Magic Backpack') : `${t('Magic Backpack')} ×${count}`;
  // The picture of the Magic Backpack (item 14/162), rendered from its model like the item pictures of the exchange page.
  function backpackPicture(className) {
    const img = element('img', className);
    img.src = '/img/items/14-162.webp?v=1';
    img.alt = t('Magic Backpack');
    img.width = 96;
    img.height = 96;
    return img;
  }

  function statusPicture(source) {
    const img = element('img', 'choice-img');
    img.src = source;
    img.alt = '';
    img.width = 96;
    img.height = 96;
    return img;
  }

  // A package has the mark of a name change, an order has the new name itself.
  const isNameChange = (item) => !!(item.nameChange || item.newName);

  // A package (or an order, which has the same fields) gives Magic Backpacks, another name, or the VIP and Legend status, also both together.
  function packagePictures(item) {
    if (isNameChange(item)) return [statusPicture('/img/name-change.svg?v=1')];
    if (item.backpacks) return [backpackPicture('choice-img')];
    const crown = item.vipDays >= 30 ? 'gold' : item.vipDays >= 14 ? 'silver' : 'bronze';
    return [
      item.vipDays && statusPicture(`/img/vip/crown-${crown}.webp`),
      item.legendDays && statusPicture('/img/legend.webp?v=1'),
    ].filter(Boolean);
  }

  function packageName(item) {
    if (isNameChange(item)) return t('Name change');
    if (item.backpacks) return backpacks(item.backpacks);
    if (item.vipDays === item.legendDays) return `VIP + Legend · ${days(item.vipDays)}`;
    return [item.vipDays && `VIP · ${days(item.vipDays)}`, item.legendDays && `Legend · ${days(item.legendDays)}`].filter(Boolean).join(' + ');
  }

  const date = (value) => georgian
    ? georgianDate(value, { time: true })
    : new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  function showError(text) {
    message.textContent = t(text);
    message.className = 'form-message error';
  }

  function markField(name, error, parent = form) {
    const field = parent.querySelector(`[data-field="${name}"]`);
    const hint = field.querySelector('.hint');
    field.classList.toggle('invalid', !!error);
    hint.textContent = error ? t(error) : t(hint.dataset.hint);
  }

  const isName = (text) => /^[A-Za-z0-9]{3,10}$/.test(text);
  const signInNeeded = form.querySelector('[data-signin-needed]');
  let ownCharacters = null;

  // Only the owner can change a name, so the page offers the characters of the signed in player, or the way to the sign-in.
  async function loadOwnCharacters() {
    if (ownCharacters) return;
    try {
      const response = await fetch('/api/account/me', { cache: 'no-store' });
      signInNeeded.hidden = response.status !== 401;
      if (!response.ok) return;
      ownCharacters = (await response.json()).account.characters.map((c) => c.name);
      form.querySelector('datalist').replaceChildren(...ownCharacters.map((name) => {
        const option = element('option');
        option.value = name;
        return option;
      }));
      if (ownCharacters.length === 1 && !form.character.value) form.character.value = ownCharacters[0];
    } catch {
      // The order tells what's wrong.
    }
  }

  function choice(name, value, checked, parts) {
    const label = element('label', 'choice');
    const input = element('input');
    input.type = 'radio';
    input.name = name;
    input.value = value;
    input.checked = checked;
    label.append(input, ...parts);
    return label;
  }

  function methodLogos(names) {
    const box = element('span', 'method-logos');
    box.append(...names.map((name) => {
      const img = element('img');
      img.src = `/img/pay/${name}.svg`;
      img.alt = logoNames[name];
      img.title = logoNames[name];
      // The logo of the bank is wider than high; the coins are round.
      img.width = name === 'bog' ? 31 : 26;
      img.height = 26;
      return img;
    }));
    return box;
  }

  const checkedValue = (name) => form.querySelector(`input[name="${name}"]:checked`)?.value;
  const selectedPackage = () => options.packages.find((p) => p.id === checkedValue('package'));

  // The page has a section for each kind of package.
  const groupOf = (item) => item.nameChange ? 'name' : item.backpacks ? 'backpack' : item.vipDays && item.legendDays ? 'both' : item.legendDays ? 'legend' : 'vip';

  // The section already names the kind, so its packages only show how much they give.
  function shortName(item) {
    if (item.nameChange) return t('New name');
    if (item.backpacks) {
      const rows = 4 * item.backpacks;
      return pick({
        en: `+${rows} rows`,
        ru: `+${rows} ${{ one: 'ряд', few: 'ряда', many: 'рядов', other: 'ряда' }[new Intl.PluralRules('ru-RU').select(rows)]}`,
        ka: `+${rows} რიგი`,
      });
    }
    return item.vipDays && item.legendDays && item.vipDays !== item.legendDays ? packageName(item) : days(item.vipDays || item.legendDays);
  }

  // The price for the method; a package which can't be paid with it shows a price in the same currency, or else in any.
  function priceOf(item, method) {
    const methods = Object.keys(item.prices);
    const shown = [method, ...methods.filter((m) => currencyOf[m] === currencyOf[method]), ...methods].find((m) => item.prices[m] !== undefined);
    return money(item.prices[shown], currencyOf[shown]);
  }

  // The method which the donor clicked. It's kept while another package can't be paid with it.
  let wantedMethod = null;

  // Shows the prices for the method, and disables the methods which can't take the payment of the package,
  // e.g. NOWPayments below its minimum amount.
  function update() {
    const item = selectedPackage();
    const inputs = [...methodsBox.querySelectorAll('input')];
    for (const input of inputs) {
      input.disabled = item.prices[input.value] === undefined;
      input.closest('.choice').querySelector('[data-method-text]').textContent = t(input.disabled
        ? 'The price of this package is too low for this method.'
        : methodInfo[input.value].text);
    }

    const method = (inputs.find((i) => !i.disabled && i.value === wantedMethod) ?? inputs.find((i) => !i.disabled)).value;
    for (const input of inputs) input.checked = input.value === method;
    for (const label of packagesBox.querySelectorAll('.choice')) {
      label.querySelector('.price').textContent = priceOf(options.packages.find((p) => p.id === label.querySelector('input').value), method);
    }

    const price = priceOf(item, method);
    form.querySelector('[data-field="newName"]').hidden = !item.nameChange;
    if (item.nameChange) loadOwnCharacters();
    else signInNeeded.hidden = true;
    form.querySelector('[data-total]').textContent = price;
    form.querySelector('[data-chosen]').textContent = `${packageName(item)} · ${t(item.backpacks || item.nameChange ? 'only for this character' : 'for the whole account')}`;
    bar.querySelector('[data-bar-chosen]').textContent = packageName(item);
    bar.querySelector('[data-bar-total]').textContent = price;
  }

  function packageChoice(item, checked) {
    const pictures = element('span', 'choice-pictures');
    pictures.append(...packagePictures(item));
    const text = element('span', 'choice-text');
    text.append(element('b', '', shortName(item)), element('span', 'price'));
    return choice('package', item.id, checked, [pictures, text]);
  }

  function methodChoice(method) {
    const text = element('span', 'choice-text');
    const description = element('span');
    description.dataset.methodText = '';
    text.append(element('b', '', t(methodInfo[method].title)), description);
    return choice('method', method, false, [methodLogos(methodInfo[method].logos), text]);
  }

  function renderForm() {
    const methods = options.methods.filter((m) => methodInfo[m])
      .sort((a, b) => methodOrder.indexOf(a) - methodOrder.indexOf(b));
    options.packages = options.packages.filter((p) => methods.some((m) => p.prices[m] !== undefined));
    if (!options.packages.length) {
      empty.textContent = t('Donations are not open yet. Please come back later.');
      return;
    }

    // The sections and their packages keep the order of the settings.
    const used = new Set(options.packages.map(groupOf));
    for (const kind of used) {
      const group = packagesBox.querySelector(`[data-group="${kind}"]`);
      group.querySelector('.choice-grid').replaceChildren(...options.packages.filter((p) => groupOf(p) === kind).map((p) => packageChoice(p, p === options.packages[0])));
      packagesBox.append(group);
    }
    for (const group of packagesBox.querySelectorAll('[data-group]')) group.hidden = !used.has(group.dataset.group);
    details.querySelector('[data-name-perks]').hidden = !used.has('name');
    // The way back from the sign-in: the account page leads to #name.
    if (location.hash === '#name' && used.has('name')) packagesBox.querySelector('[data-group="name"] input').checked = true;

    methodsBox.replaceChildren(...methods.map(methodChoice));
    methodsBox.addEventListener('change', (event) => {
      wantedMethod = event.target.value;
      update();
    });
    packagesBox.addEventListener('change', update);
    update();
    empty.hidden = true;
    form.hidden = false;
    if (location.hash === '#name' && used.has('name')) form.querySelector('[data-checkout]').scrollIntoView();

    // While the button of the form is out of view, the bar at the bottom shows the choice and leads to it.
    new IntersectionObserver(([entry]) => { bar.hidden = form.hidden || entry.isIntersecting; }).observe(submit);
  }

  function copyButton(value) {
    const button = element('button', 'copy-btn', t('Copy'));
    button.type = 'button';
    button.addEventListener('click', async () => {
      try {
        await navigator.clipboard.writeText(value);
        button.textContent = t('Copied!');
      } catch {
        button.textContent = value;
      }
      setTimeout(() => { button.textContent = t('Copy'); }, 1800);
    });
    return button;
  }

  function payRow(label, value, copy, important) {
    const row = element('div', important ? 'pay-row important' : 'pay-row');
    row.append(element('span', '', t(label)), element('b', '', value));
    row.append(copy ? copyButton(copy) : element('i'));
    return row;
  }

  function statusLine(kind, text, spinning) {
    const line = element('div', `order-status ${kind}`);
    if (spinning) line.append(element('span', 'spinner'));
    line.append(element('span', '', text));
    return line;
  }

  // The paid name isn't free anymore: the donor chooses another one for the same order.
  function anotherNameForm(order) {
    const box = element('form');
    box.noValidate = true;
    const field = element('div', 'field');
    field.dataset.field = 'newName';
    const label = element('label', '', t('New name'));
    label.htmlFor = 'another-name';
    const input = element('input');
    input.id = 'another-name';
    input.name = 'newName';
    input.type = 'text';
    input.maxLength = 10;
    input.autocomplete = 'off';
    input.autocapitalize = 'off';
    input.spellcheck = false;
    const hint = element('div', 'hint');
    hint.dataset.hint = 'The name must have 3 to 10 letters (a-z) or digits.';
    hint.textContent = t(hint.dataset.hint);
    field.append(label, input, hint);
    const button = element('button', 'btn btn-red', t('Use this name'));
    button.type = 'submit';
    box.append(field, button);
    input.addEventListener('input', () => markField('newName', null, box));
    box.addEventListener('submit', async (event) => {
      event.preventDefault();
      const newName = input.value.trim();
      if (!isName(newName)) {
        markField('newName', 'The name must have 3 to 10 letters (a-z) or digits.', box);
        input.focus();
        return;
      }

      button.disabled = true;
      try {
        const response = await fetch(`/api/donate/orders/${encodeURIComponent(order.id)}/name`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ newName }),
        });
        const result = await response.json().catch(() => ({}));
        if (response.ok) renderOrder(result);
        else markField('newName', result.error || 'Something went wrong. Please try again.', box);
      } catch {
        markField('newName', 'The server could not be reached. Please try again.', box);
      } finally {
        button.disabled = false;
      }
    });
    return box;
  }

  function renderOrder(order) {
    const what = element('p', order.backpacks ? 'order-item' : '');
    if (order.backpacks) what.append(backpackPicture('order-img'));
    what.append(order.newName
      ? `${packageName(order)}: ${order.character} → ${order.newName}`
      : `${packageName(order)} ${t('for')} ${order.character}`);
    const parts = [element('h2', '', `${t('Order')} ${order.code}`), what];

    let poll = 0;
    if (order.status === 'pending' && order.bank) {
      const amount = money(order.amount, order.currency);
      const box = element('div', 'pay-box');
      box.append(
        payRow('Amount', amount, String(order.amount)),
        payRow('Recipient', order.bank.holder, order.bank.holder),
        payRow('IBAN', order.bank.iban, order.bank.iban),
      );
      if (order.bank.bank) box.append(payRow('Bank', order.bank.bank));
      if (order.bank.bic) box.append(payRow('BIC / SWIFT', order.bank.bic, order.bank.bic));
      box.append(payRow('Purpose / reference', order.code, order.code, true));
      parts.push(
        box,
        element('div', 'pay-warning', t('Write only the code {code} into the purpose of the transfer. Without it we can\'t match your payment.').replace('{code}', order.code)),
        statusLine('', t('Waiting for your transfer. We check the bank by hand, usually within 24 hours. Keep this page or the code.'), true),
      );
      poll = 30000;
    } else if (order.status === 'pending' && order.payPal) {
      const box = element('div', 'pay-box');
      box.append(payRow('Amount', `${money(order.amount, order.currency)} (${order.currency})`, String(order.amount)));
      if (order.payPal.email) box.append(payRow('PayPal e-mail', order.payPal.email, order.payPal.email));
      box.append(payRow('Note / message', order.code, order.code, true));
      parts.push(
        box,
        element('div', 'pay-warning', t('Write only the code {code} into the note of the payment. Without it we can\'t match your payment.').replace('{code}', order.code)),
      );
      // The page doesn't open the link by itself: the donor has to see the code for the note first.
      if (order.payPal.url) {
        const pay = element('a', 'btn btn-red', t('Pay with PayPal'));
        pay.href = order.payPal.url;
        pay.target = '_blank';
        pay.rel = 'noopener';
        parts.push(pay);
      }
      parts.push(statusLine('', t('Waiting for your payment. We check PayPal by hand, usually within 24 hours. Keep this page or the code.'), true));
      poll = 30000;
    } else if (order.status === 'pending') {
      const box = element('div', 'pay-box');
      box.append(payRow('Amount', money(order.amount, order.currency) + ' ' + t('in crypto')));
      const pay = element('a', 'btn btn-red', t(order.method === 'nowPayments' ? 'Pay with crypto' : 'Pay with @CryptoBot'));
      pay.href = order.payUrl;
      pay.target = '_blank';
      pay.rel = 'noopener';
      parts.push(box, pay);
      if (order.paymentStatus === 'partially_paid') {
        parts.push(element('div', 'pay-warning', t('Less than the price has arrived. Send the rest to the same address on the payment page, or contact us with the order code.')));
      } else if (['confirming', 'confirmed', 'sending'].includes(order.paymentStatus)) {
        parts.push(statusLine('', t('Your payment was seen. Waiting for the confirmations of the network, which can take a while. This page updates by itself.'), true));
      } else {
        parts.push(statusLine('', t('Waiting for the payment. This page updates by itself.'), true));
      }
      poll = 5000;
    } else if (order.status === 'paid' && order.backpacks) {
      parts.push(statusLine('', order.waitingForLogout
        ? t('Payment received. You are still in the game: leave it (close the game or go back to the server selection) and wait here a few seconds until it says Done. Then log in again.')
        : t('Payment received. The Magic Backpack is being given…'), true));
      poll = order.waitingForLogout ? 4000 : 10000;
    } else if (order.status === 'paid') {
      parts.push(statusLine('', order.waitingForLogout
        ? t('Payment received. You are still in the game: leave it (close the game or go back to the server selection) and wait here a few seconds until it says Done. Then log in again.')
        : t('Payment received. The reward is being given…'), true));
      poll = order.waitingForLogout ? 4000 : 10000;
    } else if (order.status === 'delivered' && order.backpacks) {
      parts.push(statusLine('done', `✓ ${t("Done! The inventory of {character} is larger now: it's no item, the new rows are already open. In the game, press K (or the expand button of the inventory) to see them; if you were in the game, select the character again first.").replace('{character}', order.character)} ${t('Thank you for your support!')}`));
    } else if (order.status === 'delivered' && order.newName) {
      parts.push(statusLine('done', `✓ ${t('Done! {character} is called {name} now.').replace('{character}', order.character).replace('{name}', order.newName)} ${t('Thank you for your support!')}`));
    } else if (order.needsAnotherName) {
      parts.push(
        statusLine('bad', t('We have your payment, but {name} can\'t be used: somebody else has this name now. Choose another one, you don\'t pay again.').replace('{name}', order.newName)),
        anotherNameForm(order),
      );
    } else if (order.status === 'delivered') {
      const until = (name, end) => end ? `${name} ${t('until {date}').replace('{date}', date(end))}` : name;
      const given = [order.vipDays && until('VIP', order.vipUntilUtc), order.legendDays && until('Legend', order.legendUntilUtc)].filter(Boolean).join(', ');
      parts.push(statusLine('done', `✓ ${t('Done! The account of {character} has: {status}.').replace('{character}', order.character).replace('{status}', given)} ${t('Thank you for your support!')}`));
    } else if (order.status === 'expired') {
      parts.push(statusLine('bad', t('The invoice has expired without a payment. Start a new order.')));
    } else if (order.status === 'cancelled') {
      parts.push(statusLine('bad', t('This order was cancelled.')));
    } else {
      parts.push(statusLine('bad', t('We are checking this order. If it takes long, contact us with the order code.')));
    }

    const again = element('a', '', t('Start a new order'));
    again.href = location.pathname;
    const below = element('p', 'below');
    below.append(again);
    parts.push(below);

    orderBox.replaceChildren(...parts);
    orderBox.hidden = false;
    form.hidden = true;
    bar.hidden = true;
    details.hidden = true;
    empty.hidden = true;

    clearTimeout(pollTimer);
    if (poll) pollTimer = setTimeout(() => loadOrder(order.id), poll);
  }

  async function loadOrder(id) {
    try {
      const response = await fetch(`/api/donate/orders/${encodeURIComponent(id)}`, { cache: 'no-store' });
      if (response.status === 404) {
        history.replaceState(null, '', location.pathname);
        return false;
      }
      if (response.ok) {
        renderOrder(await response.json());
        return true;
      }
    } catch {
      // Shown again at the next try.
    }
    pollTimer = setTimeout(() => loadOrder(id), 15000);
    return true;
  }

  form.character.addEventListener('input', () => markField('character', null));
  form.newName.addEventListener('input', () => markField('newName', null));

  bar.querySelector('[data-bar-button]').addEventListener('click', () => {
    if (form.character.value.trim()) {
      submit.scrollIntoView({ block: 'center' });
      submit.focus({ preventScroll: true });
    } else {
      form.querySelector('[data-checkout]').scrollIntoView();
      form.character.focus({ preventScroll: true });
    }
  });

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    message.className = 'form-message';
    const character = form.character.value.trim();
    if (!isName(character)) {
      markField('character', 'Enter the name of your character.');
      form.character.focus();
      return;
    }

    const newName = selectedPackage().nameChange ? form.newName.value.trim() : undefined;
    if (newName !== undefined && !isName(newName)) {
      markField('newName', 'The name must have 3 to 10 letters (a-z) or digits.');
      form.newName.focus();
      return;
    }

    submit.disabled = true;
    submit.textContent = t('Please wait…');
    try {
      const response = await fetch('/api/donate/orders', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          character,
          method: checkedValue('method'),
          package: checkedValue('package'),
          newName,
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (response.ok) {
        history.replaceState(null, '', `${location.pathname}?order=${result.id}`);
        renderOrder(result);
        orderBox.scrollIntoView();
        if (result.payUrl) window.open(result.payUrl, '_blank', 'noopener');
        return;
      }
      if (result.field === 'character' || result.field === 'newName') {
        markField(result.field, result.error);
        form[result.field].focus();
      } else {
        // The session of the account page may be over since the page was opened.
        if (result.field === 'signin') signInNeeded.hidden = false;
        showError(result.error || 'Something went wrong. Please try again.');
      }
    } catch {
      showError('The server could not be reached. Please try again.');
    } finally {
      submit.disabled = false;
      submit.textContent = t('Go to payment');
    }
  });

  (async () => {
    const id = new URLSearchParams(location.search).get('order');
    if (id && await loadOrder(id)) return;
    try {
      const response = await fetch('/api/donate/options', { cache: 'no-store' });
      options = await response.json();
      renderForm();
    } catch {
      empty.textContent = t('The server could not be reached. Please try again.');
    }
  })();
})();
