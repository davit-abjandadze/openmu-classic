'use strict';

// The donation page: the donor chooses a character, a payment method and a package, and gets an order.
// A bank transfer shows the account and the code for the purpose; a crypto payment opens the CryptoBot
// or the invoice page of NOWPayments. The order is kept in the address (?order=...), so a reload or a
// later visit shows its state.
(() => {
  const { language, georgian, georgianDate, pick, t } = window.OldMuLocale;
  const form = document.getElementById('donate-form');
  const message = form.querySelector('[data-message]');
  const submit = form.querySelector('[data-submit]');
  const methodsBox = form.querySelector('[data-methods]');
  const packagesBox = form.querySelector('[data-packages]');
  const packagesNote = element('p', 'choice-note', t("Cheaper packages can't be paid this way, because the payment service has a minimum amount. Choose another payment method for them."));
  packagesNote.hidden = true;
  packagesBox.after(packagesNote);
  const orderBox = document.querySelector('[data-order]');
  const empty = document.querySelector('[data-empty]');
  const locale = { en: 'en-US', ru: 'ru-RU', ka: 'ka-GE' }[language];
  let options = null;
  let pollTimer = null;

  // The logos are pictures of /img/pay; those of NOWPayments are the coins which its text names.
  const methodInfo = {
    nowPayments: { title: 'Crypto (any wallet)', text: 'USDC, USDT, BTC, ETH, LTC and more from any wallet or exchange (Coinbase, Binance, Kraken, MetaMask, …). Confirmed automatically.', logos: ['usdc', 'usdt', 'btc', 'eth', 'ltc'] },
    cryptoBot: { title: 'Crypto (Telegram)', text: 'USDT, TON, BTC and more through @CryptoBot. Confirmed automatically.', logos: ['telegram'] },
    bog: { title: 'Georgian bank transfer', text: 'In GEL, from a Georgian bank (Bank of Georgia, TBC, …).', logos: ['bog'] },
  };
  const logoNames = { usdc: 'USDC', usdt: 'USDT', btc: 'Bitcoin', eth: 'Ethereum', ltc: 'Litecoin', telegram: 'Telegram', bog: 'Bank of Georgia' };
  const currencyOf = { nowPayments: 'USD', cryptoBot: 'USD', bog: 'GEL' };
  const isCrypto = (method) => method === 'cryptoBot' || method === 'nowPayments';
  // Telegram's CryptoBot is common in Russia, a bank transfer in Georgia; elsewhere a wallet or an exchange is,
  // so each page shows its usual one first.
  const methodOrder = pick({
    en: ['nowPayments', 'cryptoBot', 'bog'],
    ru: ['cryptoBot', 'nowPayments', 'bog'],
    ka: ['bog', 'nowPayments', 'cryptoBot'],
  });

  const money = (amount, currency) => new Intl.NumberFormat(locale, { style: 'currency', currency, maximumFractionDigits: 2 }).format(amount);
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

  function vipPicture(vipDays) {
    const crown = vipDays >= 30 ? 'gold' : vipDays >= 14 ? 'silver' : 'bronze';
    const img = element('img', 'choice-img');
    img.src = `/img/vip/crown-${crown}.webp`;
    img.alt = '';
    img.width = 96;
    img.height = 96;
    return img;
  }

  const packageName = (vipDays, backpackCount) => backpackCount ? backpacks(backpackCount) : `VIP · ${days(vipDays)}`;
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

  function markCharacter(error) {
    const field = form.querySelector('[data-field="character"]');
    const hint = field.querySelector('.hint');
    field.classList.toggle('invalid', !!error);
    hint.textContent = error ? t(error) : t(hint.dataset.hint);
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

  function selectedMethod() {
    return form.querySelector('input[name="method"]:checked')?.value;
  }

  // A method without a price for a package can't take its payment, e.g. NOWPayments below its minimum amount.
  function renderPackages() {
    const method = selectedMethod();
    const available = options.packages.filter((p) => p.prices[method] !== undefined);
    const current = form.querySelector('input[name="package"]:checked')?.value;
    const checked = available.some((p) => p.id === current) ? current : available[0]?.id;
    packagesNote.hidden = available.length === options.packages.length;
    packagesBox.replaceChildren(...available.map((p) => choice('package', p.id, p.id === checked, [
      p.backpacks ? backpackPicture('choice-img') : vipPicture(p.vipDays),
      element('b', '', packageName(p.vipDays, p.backpacks)),
      element('span', 'price', money(p.prices[method], currencyOf[method])),
      element('span', '', [
        p.backpacks ? t('+{rows} inventory rows for this character').replace('{rows}', 4 * p.backpacks) : '',
        isCrypto(method) ? t('paid in crypto at the current rate') : '',
      ].filter(Boolean).join(' · ') || ' '),
    ])));
  }

  function renderForm() {
    if (!options.methods.length || !options.packages.length) {
      empty.textContent = t('Donations are not open yet. Please come back later.');
      return;
    }

    const methods = options.methods.filter((m) => methodInfo[m])
      .sort((a, b) => methodOrder.indexOf(a) - methodOrder.indexOf(b));
    methodsBox.replaceChildren(...methods.map((m, index) => choice('method', m, index === 0, [
      methodLogos(methodInfo[m].logos),
      element('b', '', t(methodInfo[m].title)),
      element('span', '', t(methodInfo[m].text)),
    ])));
    methodsBox.addEventListener('change', renderPackages);
    renderPackages();
    empty.hidden = true;
    form.hidden = false;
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

  function renderOrder(order) {
    const what = element('p', order.backpacks ? 'order-item' : '');
    if (order.backpacks) what.append(backpackPicture('order-img'));
    what.append(`${packageName(order.vipDays, order.backpacks)} ${t('for')} ${order.character}`);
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
        : t('Payment received. The VIP status is being given…'), true));
      poll = order.waitingForLogout ? 4000 : 10000;
    } else if (order.status === 'delivered' && order.backpacks) {
      parts.push(statusLine('done', `✓ ${t("Done! The inventory of {character} is larger now: it's no item, the new rows are already open. In the game, press K (or the expand button of the inventory) to see them; if you were in the game, select the character again first.").replace('{character}', order.character)} ${t('Thank you for your support!')}`));
    } else if (order.status === 'delivered') {
      const until = order.vipUntilUtc ? ' ' + t('until {date}').replace('{date}', date(order.vipUntilUtc)) : '';
      parts.push(statusLine('done', `✓ ${t('Done! The account of {character} is VIP').replace('{character}', order.character)}${until}. ${t('Thank you for your support!')}`));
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

  form.character.addEventListener('input', () => markCharacter(null));

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    message.className = 'form-message';
    const character = form.character.value.trim();
    if (!/^[A-Za-z0-9]{3,10}$/.test(character)) {
      markCharacter('Enter the name of your character.');
      form.character.focus();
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
          method: selectedMethod(),
          package: form.querySelector('input[name="package"]:checked')?.value,
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (response.ok) {
        history.replaceState(null, '', `${location.pathname}?order=${result.id}`);
        renderOrder(result);
        if (result.payUrl) window.open(result.payUrl, '_blank', 'noopener');
        return;
      }
      if (result.field === 'character') {
        markCharacter(result.error);
        form.character.focus();
      } else {
        showError(result.error || 'Something went wrong. Please try again.');
      }
    } catch {
      showError('The server could not be reached. Please try again.');
    } finally {
      submit.disabled = false;
      submit.textContent = t('Continue');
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
