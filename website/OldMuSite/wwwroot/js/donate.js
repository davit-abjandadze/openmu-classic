'use strict';

// The donation page: a signed in player chooses how many Mu Coins and a payment method, and gets an order.
// A bank transfer, a PayPal or a lava.top payment shows the account and the code for its purpose; a crypto payment
// opens the CryptoBot or the invoice page of NOWPayments. The order is kept in the address (?order=...), so a reload or a
// later visit shows its state. The service panel uses the same purchase endpoint as the account shop.
(() => {
  const { page, pick, t } = window.OldMuLocale;
  const { choice, coins, days, element, kind, money, name: packageName, pictures: packagePictures, progress, statusLine } = window.OldMuPackages;
  const form = document.getElementById('donate-form');
  const message = form.querySelector('[data-message]');
  const submit = form.querySelector('[data-submit]');
  const methodsBox = form.querySelector('[data-methods]');
  const packagesBox = form.querySelector('[data-packages]');
  const bar = document.querySelector('[data-bar]');
  const details = document.querySelector('[data-details]');
  const orderBox = document.querySelector('[data-order]');
  const empty = document.querySelector('[data-empty]');
  const signInPage = page('/account?for=donate');
  // What was chosen before the way to the sign-in and back.
  const rememberedChoice = 'oldmu_donation';
  // The package which is chosen at first costs at least this much.
  const suggestedDollars = 20;
  let options = null;
  let pollTimer = null;

  // The logos are pictures of /img/pay; those of NOWPayments are the coins which its text names.
  const methodInfo = {
    payPal: { title: 'PayPal', text: 'In USD. We check it by hand, usually within 24 hours.', logos: ['paypal'] },
    nowPayments: { title: 'Crypto (any wallet)', text: 'USDT, USDC, BTC, ETH, LTC and more. Confirmed automatically.', logos: ['usdc', 'usdt', 'btc', 'eth', 'ltc'] },
    cryptoBot: { title: 'Crypto (Telegram)', text: 'USDT, TON, BTC and more through @CryptoBot. Confirmed automatically.', logos: ['telegram'] },
    lavaTop: { title: 'Russian card or SBP', text: 'In RUB through lava.top. We check it by hand, usually within 24 hours.', logos: ['lava'] },
    bog: { title: 'Georgian bank transfer', text: 'In GEL. We check it by hand, usually within 24 hours.', logos: ['bog'] },
  };
  const logoNames = { usdc: 'USDC', usdt: 'USDT', btc: 'Bitcoin', eth: 'Ethereum', ltc: 'Litecoin', telegram: 'Telegram', bog: 'Bank of Georgia', paypal: 'PayPal', lava: 'lava.top' };
  const currencyOf = { nowPayments: 'USD', cryptoBot: 'USD', payPal: 'USD', lavaTop: 'RUB', bog: 'GEL' };
  // Russian cards only work with lava.top, a bank transfer is common in Georgia; elsewhere PayPal is,
  // so each page shows its usual one first.
  const methodOrder = pick({
    en: ['payPal', 'nowPayments', 'cryptoBot', 'lavaTop', 'bog'],
    ru: ['lavaTop', 'cryptoBot', 'nowPayments', 'payPal', 'bog'],
    ka: ['bog', 'payPal', 'nowPayments', 'cryptoBot', 'lavaTop'],
  });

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

  function methodLogos(names) {
    const box = element('span', 'method-logos');
    box.append(...names.map((name) => {
      const img = element('img');
      img.src = `/img/pay/${name}.svg`;
      img.alt = logoNames[name];
      img.title = logoNames[name];
      // The logos of the bank and of lava.top are wider than high; the coins are round.
      img.width = { bog: 31, lava: 52 }[name] ?? 26;
      img.height = 26;
      return img;
    }));
    return box;
  }

  const checkedValue = (name) => form.querySelector(`input[name="${name}"]:checked`)?.value;
  const selectedPackage = () => options.packages.find((p) => p.id === checkedValue('package'));

  // The price for the method; a package which can't be paid with it shows a price in the same currency, or else in any.
  function priceOf(item, method) {
    const methods = Object.keys(item.prices);
    const shown = [method, ...methods.filter((m) => currencyOf[m] === currencyOf[method]), ...methods].find((m) => item.prices[m] !== undefined);
    return money(item.prices[shown], currencyOf[shown]);
  }

  // The method which the donor clicked. It's kept while another package can't be paid with it.
  let wantedMethod = null;

  // Shows the prices for the method, and disables the methods which can't take the payment of the Mu Coins,
  // e.g. NOWPayments below its minimum amount.
  function update() {
    const item = selectedPackage();
    const inputs = [...methodsBox.querySelectorAll('input')];
    for (const input of inputs) {
      input.disabled = item.prices[input.value] === undefined;
      input.closest('.choice').querySelector('[data-method-text]').textContent = t(input.disabled
        ? 'This amount is too low for this method.'
        : methodInfo[input.value].text);
    }

    const method = (inputs.find((i) => !i.disabled && i.value === wantedMethod) ?? inputs.find((i) => !i.disabled)).value;
    for (const input of inputs) input.checked = input.value === method;
    for (const label of packagesBox.querySelectorAll('.choice')) {
      label.querySelector('.price').textContent = priceOf(options.packages.find((p) => p.id === label.querySelector('input').value), method);
    }

    const price = priceOf(item, method);
    form.querySelector('[data-total]').textContent = price;
    form.querySelector('[data-chosen]').textContent = packageName(item);
    bar.querySelector('[data-bar-chosen]').textContent = packageName(item);
    bar.querySelector('[data-bar-total]').textContent = price;
  }

  function packageChoice(item, checked) {
    const text = element('span', 'choice-text');
    text.append(element('b', '', packageName(item)), element('span', 'price'));
    return choice('package', item.id, checked, [packagePictures(item), text]);
  }

  function methodChoice(method) {
    const text = element('span', 'choice-text');
    const description = element('span');
    description.dataset.methodText = '';
    text.append(element('b', '', t(methodInfo[method].title)), description);
    return choice('method', method, false, [methodLogos(methodInfo[method].logos), text]);
  }

  const submitText = () => options.account ? 'Go to payment' : 'Sign in to continue';

  const buy = document.getElementById('service-buy');
  const buyButton = buy.querySelector('button');
  const buyError = buy.querySelector('[data-buy-error]');
  const buySummary = buy.querySelector('[data-buy-summary]');
  const buyBalance = buy.querySelector('[data-buy-balance]');
  const buyFields = buy.querySelector('[data-buy-fields]');
  const topup = buy.querySelector('a.catalog-topup');
  const signIn = buy.querySelector('[data-buy-signin]');
  let activeCard = null;
  const pendingRequests = new Map();
  let currentBox = null;
  let accountLoad = null;
  let shopper = null;
  let buying = false;

  function selectedOffer() {
    const id = currentBox?.querySelector('input:checked')?.value;
    return options.services.find((item) => item.id === id);
  }

  function purchaseError(message) {
    buyError.textContent = message;
    buyError.hidden = !message;
  }

  function purchaseState() {
    const item = selectedOffer();
    if (!item || !shopper) return;
    const { account, coins: balance } = shopper;
    const enough = balance >= item.price;
    const owned = (item.farmReturn && account.hasFarmReturn) || (item.vaultExpansion && account.isVaultExtended);
    const character = account.characters.find((entry) => entry.name === buy.character.value);
    buyBalance.textContent = account.loginName + ' · ' + coins(balance);
    buyFields.hidden = !enough || !character || !(item.backpacks || item.nameChange || item.classChange);
    buy.newName.closest('.field').hidden = !item.nameChange;
    buy.newClass.closest('.field').hidden = !item.classChange;
    if (character && item.classChange) {
      const chosen = buy.newClass.value;
      const names = window.OldMuClasses.otherClasses(character.characterClass);
      buy.newClass.replaceChildren(...names.map((name) => new Option(t(name), name)));
      if (names.includes(chosen)) buy.newClass.value = chosen;
    }
    buyButton.hidden = owned || !enough || !character;
    topup.hidden = owned || enough || form.hidden;
    buyButton.textContent = t('Buy for {price}').replace('{price}', coins(item.price));
    buySummary.textContent = owned ? t('Active without an end')
      : !enough ? t('You need {missing} more for this.').replace('{missing}', coins(item.price - balance))
      : !character ? t('Create a character in the game first.')
      : t('After this purchase you still have {rest}.').replace('{rest}', coins(balance - item.price));
  }

  function showSignIn() {
    shopper = null;
    buyBalance.textContent = '';
    buySummary.textContent = '';
    buyFields.hidden = buyButton.hidden = true;
    signIn.textContent = t('Sign in to continue');
    signIn.hidden = false;
    topup.hidden = form.hidden;
  }

  // Recheck the balance and permanent unlocks each time the panel opens.
  async function startPurchase(box) {
    accountLoad?.abort();
    currentBox = box;
    shopper = null;
    buy.reset();
    box.querySelector('.catalog-rates').after(buy);
    buyFields.hidden = buyButton.hidden = topup.hidden = signIn.hidden = true;
    buySummary.textContent = '';
    purchaseError('');
    buyBalance.textContent = t('Please wait…');
    const load = new AbortController();
    accountLoad = load;
    try {
      const response = await fetch('/api/account/me', { cache: 'no-store', signal: load.signal });
      if (load.signal.aborted) return;
      if (response.status === 401) return showSignIn();
      if (!response.ok) throw new Error();
      const result = await response.json();
      if (load.signal.aborted) return;
      shopper = result;
      buy.character.replaceChildren(...result.account.characters.map(({ name }) => new Option(name)));
      const radios = [...box.querySelectorAll('input')];
      const affordable = radios.find((radio) => options.services.some((item) => item.id === radio.value && item.price <= result.coins));
      if (!selectedOffer()) (affordable || radios[0]).checked = true;
      purchaseState();
    } catch {
      if (load.signal.aborted) return;
      showSignIn();
      purchaseError(t('The server could not be reached. Please try again.'));
    }
  }

  details.addEventListener('change', () => {
    purchaseError('');
    purchaseState();
  });

  buy.addEventListener('submit', async (event) => {
    event.preventDefault();
    const item = selectedOffer();
    if (!shopper || buying || !item || buyButton.hidden || item.price > shopper.coins) return;
    const name = buy.newName.value.trim();
    if (item.nameChange && !/^[A-Za-z0-9]{3,10}$/.test(name)) {
      purchaseError(t('The name must have 3 to 10 letters (a-z) or digits.'));
      buy.newName.focus();
      return;
    }
    const purchase = {
      package: item.id, price: item.price, character: buy.character.value,
      newName: item.nameChange ? name : null, newClass: item.classChange ? buy.newClass.value : null,
    };
    // An interrupted response may already have charged the balance. Retry the same purchase with its original id.
    const key = JSON.stringify([shopper.account.loginName, purchase]);
    purchase.requestId = pendingRequests.get(key) || crypto.randomUUID();
    pendingRequests.set(key, purchase.requestId);
    buying = true;
    purchaseError('');
    const controls = [...document.querySelectorAll('[data-services] button'), ...buy.elements];
    controls.forEach((control) => { control.disabled = true; });
    buyButton.textContent = t('Please wait…');
    try {
      const response = await fetch('/api/account/purchases', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(purchase),
      });
      if (response.status === 401) return showSignIn();
      const result = await response.json();
      if (!response.ok) {
        if (response.status < 500) pendingRequests.delete(key);
        if (result.field === 'coins') await startPurchase(currentBox);
        purchaseError(t(result.error || 'Something went wrong. Please try again.'));
        return;
      }
      const { order } = result;
      history.replaceState(null, '', location.pathname + '?order=' + encodeURIComponent(order.id));
      renderOrder(order);
      pendingRequests.delete(key);
      orderBox.scrollIntoView();
    } catch {
      purchaseError(t('The server could not be reached. Please try again.'));
    } finally {
      buying = false;
      controls.forEach((control) => { control.disabled = false; });
      if (currentBox) purchaseState();
    }
  });

  function serviceCard(box, offers) {
    const heading = box.querySelector('h3');
    const rates = element('div', 'catalog-rates');
    for (const offer of offers) {
      const row = element('label');
      const radio = element('input');
      radio.type = 'radio';
      radio.name = 'offer';
      radio.value = offer.id;
      radio.setAttribute('form', 'service-buy');
      row.append(radio);
      const duration = offer.vipDays || offer.legendDays || offer.pveDays;
      const label = kind(offer) === 'both' ? packageName(offer)
        : offer.backpacks ? '×' + offer.backpacks
        : duration ? days(duration) : heading.textContent;
      row.append(element('span', '', label), element('b', '', coins(offer.price)));
      rates.append(row);
    }
    heading.after(rates);

    const card = element('button', 'catalog-row');
    card.type = 'button';
    // The fragment must land on the toggle, above the expanded content and below the fixed header.
    card.id = box.id;
    box.id = card.id + '-panel';
    card.setAttribute('aria-expanded', 'false');
    card.setAttribute('aria-controls', box.id);
    const info = element('span', 'catalog-info');
    info.append(element('strong', '', heading.textContent), element('span', '', box.dataset.summary));
    const min = Math.min(...offers.map((item) => item.price));
    const cost = element('span', 'catalog-price');
    const icon = element('img');
    icon.src = '/img/mu-coin-frost.png';
    icon.alt = 'Mu Coin';
    const price = offers.some((item) => item.price > min)
      ? pick({ en: 'From ' + min, ka: min + '-დან', ru: 'От ' + min, es: 'Desde ' + min })
      : String(min);
    cost.append(icon, price);
    card.append(heading.querySelector('img').cloneNode(), info, cost);
    card.addEventListener('click', () => {
      if (buying) return;
      if (activeCard === card) closeService();
      else openService(box, card);
    });
    return card;
  }

  function closeService(clearHash = true) {
    accountLoad?.abort();
    activeCard?.setAttribute('aria-expanded', 'false');
    activeCard = null;
    currentBox = null;
    details.hidden = true;
    if (clearHash && location.hash.startsWith('#service-')) history.replaceState(null, '', location.pathname + location.search);
  }

  function openService(box, card) {
    if (currentBox !== box) {
      if (activeCard) closeService(location.hash !== '#' + card.id);
      activeCard = card;
      card.setAttribute('aria-expanded', 'true');
      card.after(details);
      for (const service of details.querySelectorAll('[data-service]')) service.hidden = service !== box;
      box.querySelector('.service-info').open = false;
      details.hidden = false;
      startPurchase(box);
    }
    const rect = card.getBoundingClientRect();
    if (rect.top < 80 || rect.bottom + 340 > innerHeight) card.scrollIntoView({ block: 'start' });
  }

  function renderServices() {
    const catalog = document.querySelector('[data-services]');
    const filters = catalog.querySelector('.catalog-filters');
    const available = new Map();
    const daysOf = { vip: 'vipDays', legend: 'legendDays', pve: 'pveDays' };
    for (const group of catalog.querySelectorAll('[data-kinds]')) {
      for (const key of group.dataset.kinds.split(' ')) {
        // Keep a bundle discoverable from each included service.
        const offers = options.services.filter((item) => kind(item) === key
          || (kind(item) === 'both' && item[daysOf[key]]));
        const box = details.querySelector('[data-service="' + key + '"]');
        // A service whose description is commented out on the page (now the PvE buff) isn't shown.
        if (!offers.length || !box) continue;
        const card = serviceCard(box, offers);
        available.set('#' + card.id, { box, card });
        group.append(card);
      }
      if (!group.querySelector('button')) continue;
      group.hidden = false;
      const filter = element('button', '', group.querySelector('h2').textContent);
      filter.type = 'button';
      filter.setAttribute('aria-pressed', 'false');
      filter.dataset.filter = group.dataset.kinds;
      filters.append(filter);
    }
    catalog.hidden = !available.size;
    function selectFilter(selected) {
      for (const button of filters.children) button.setAttribute('aria-pressed', String(button === selected));
      for (const group of catalog.querySelectorAll('[data-kinds]')) {
        group.hidden = !group.querySelector('.catalog-row') || (!!selected.dataset.filter && group.dataset.kinds !== selected.dataset.filter);
      }
      if (activeCard?.parentElement.hidden) closeService();
    }

    filters.addEventListener('click', (event) => {
      const selected = event.target.closest('button');
      if (selected && !buying) selectFilter(selected);
    });

    // Links from the guide and account page open the same inline panel.
    const followLink = () => {
      if (buying || !orderBox.hidden) return;
      const entry = available.get(location.hash);
      if (!entry) {
        closeService();
        return;
      }
      if (entry.card.parentElement.hidden) selectFilter(filters.firstElementChild);
      openService(entry.box, entry.card);
      // Wait for the catalog and payment form to settle before aligning a deep link.
      requestAnimationFrame(() => {
        if (activeCard === entry.card) entry.card.scrollIntoView({ block: 'start', behavior: 'instant' });
      });
    };
    // Collapse before the browser measures the anchor, otherwise the form shifts during scrolling.
    for (const link of document.querySelectorAll('a[href="#donate-form"]')) {
      link.addEventListener('click', (event) => {
        if (buying) event.preventDefault();
        else closeService();
      });
    }
    window.addEventListener('hashchange', followLink);
    catalog.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && activeCard && !buying) {
        activeCard.focus({ preventScroll: true });
        closeService();
      }
    });
    followLink();
  }

  function renderForm() {
    renderServices();
    const methods = options.methods.filter((m) => methodInfo[m])
      .sort((a, b) => methodOrder.indexOf(a) - methodOrder.indexOf(b));
    options.packages = options.packages.filter((p) => methods.some((m) => p.prices[m] !== undefined));
    if (!options.packages.length) {
      empty.textContent = t('Donations are not open yet. Please come back later.');
      return;
    }

    let remembered = {};
    try {
      remembered = JSON.parse(sessionStorage.getItem(rememberedChoice)) || {};
      sessionStorage.removeItem(rememberedChoice);
    } catch {
      // Without the storage the choice starts anew.
    }
    wantedMethod = remembered.method;
    const chosen = options.packages.find((p) => p.id === remembered.package)
      || options.packages.find((p) => p.priceUsd >= suggestedDollars)
      || options.packages[0];
    packagesBox.querySelector('.choice-grid').replaceChildren(...options.packages.map((p) => packageChoice(p, p === chosen)));

    form.querySelector('[data-signed-in]').hidden = !options.account;
    form.querySelector('[data-signin-needed]').hidden = !!options.account;
    form.querySelector('[data-signin-link]').href = signInPage;
    form.querySelector('[data-login]').textContent = options.account?.login ?? '';
    form.querySelector('[data-balance]').textContent = options.account ? coins(options.account.coins) : '';
    submit.textContent = t(submitText());

    methodsBox.replaceChildren(...methods.map(methodChoice));
    methodsBox.addEventListener('change', (event) => {
      wantedMethod = event.target.value;
      update();
    });
    packagesBox.addEventListener('change', update);
    update();
    empty.hidden = true;
    form.hidden = false;
    document.querySelector('.catalog-hero .catalog-topup').hidden = false;
    if (location.hash === '#donate-form' || remembered.package) form.scrollIntoView();

    // While the button of the form is out of view, the bar at the bottom shows the choice and leads to it.
    const observer = new IntersectionObserver(() => {
      const rect = form.getBoundingClientRect();
      const button = submit.getBoundingClientRect();
      bar.hidden = form.hidden || (!details.hidden && details.getBoundingClientRect().bottom > 0)
        || rect.top >= innerHeight || document.querySelector('.catalog-hero').getBoundingClientRect().bottom > 0 || rect.bottom <= 0
        || (button.top < innerHeight && button.bottom > 0);
    });
    observer.observe(document.querySelector('.catalog-hero'));
    observer.observe(details);
    observer.observe(form);
    observer.observe(submit);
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
    const what = element('p', 'order-item');
    what.append(packagePictures(order));
    what.append(order.newName
      ? `${packageName(order)}: ${order.character} → ${order.newName}`
      : `${packageName(order)} ${order.account ? `${t('for the account')} ${order.account}` : `${t('for')} ${order.character}`}`);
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
      poll = 5000;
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
      poll = 5000;
    } else if (order.status === 'pending' && order.lavaTop) {
      const amount = money(order.amount, order.currency);
      const box = element('div', 'pay-box');
      box.append(
        payRow('Amount', amount, String(order.amount)),
        payRow('Comment on lava.top', order.code, order.code, true),
      );
      // As with PayPal, the donor has to see the code before the page of lava.top opens.
      const pay = element('a', 'btn btn-red', t('Pay on lava.top'));
      pay.href = order.lavaTop.url;
      pay.target = '_blank';
      pay.rel = 'noopener noreferrer';
      parts.push(
        box,
        element('div', 'pay-warning', t('On lava.top choose roubles, enter exactly {amount} and write only the code {code} into the comment. Without it we can\'t match your payment.')
          .replace('{amount}', amount).replace('{code}', order.code)),
        pay,
        statusLine('', t('Waiting for your payment. We check lava.top by hand, usually within 24 hours. Keep this page or the code.'), true),
      );
      poll = 5000;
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
    } else if (order.needsAnotherName) {
      parts.push(
        statusLine('bad', t('We have your payment, but {name} can\'t be used: somebody else has this name now. Choose another one, you don\'t pay again.').replace('{name}', order.newName)),
        anotherNameForm(order),
      );
    } else if (order.status === 'expired') {
      parts.push(statusLine('bad', t('The invoice has expired without a payment. Start a new order.')));
    } else {
      parts.push(progress(order));
      if (order.status === 'paid') poll = order.waitingForLogout ? 4000 : 10000;
      if (order.status === 'delivered' && order.coins > 0) {
        const spend = element('a', 'btn btn-red', t('Spend Mu Coins'));
        spend.href = page('/account#shop');
        parts.push(spend);
      }
    }

    const fromBalance = order.method === 'muCoin' || order.method === 'correction';
    const again = element('a', '', t(fromBalance ? 'To my account' : 'Start a new order'));
    again.href = fromBalance ? page('/account#shop') : location.pathname;
    const below = element('p', 'below');
    below.append(again);
    parts.push(below);

    orderBox.replaceChildren(...parts);
    orderBox.hidden = false;
    form.hidden = true;
    bar.hidden = true;
    closeService();
    document.querySelector('.catalog').hidden = true;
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

  bar.querySelector('[data-bar-button]').addEventListener('click', () => {
    submit.scrollIntoView({ block: 'center' });
    submit.focus({ preventScroll: true });
  });

  function goToSignIn() {
    try {
      sessionStorage.setItem(rememberedChoice, JSON.stringify({ package: checkedValue('package'), method: checkedValue('method') }));
    } catch {
      // The choice is made again after the sign-in.
    }
    location.href = signInPage;
  }

  form.querySelector('[data-signin-link]').addEventListener('click', (event) => {
    event.preventDefault();
    goToSignIn();
  });

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    message.className = 'form-message';
    if (!options.account) {
      goToSignIn();
      return;
    }

    submit.disabled = true;
    submit.textContent = t('Please wait…');
    try {
      const response = await fetch('/api/donate/orders', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ method: checkedValue('method'), package: checkedValue('package') }),
      });
      const result = await response.json().catch(() => ({}));
      if (response.ok) {
        history.replaceState(null, '', `${location.pathname}?order=${result.id}`);
        renderOrder(result);
        orderBox.scrollIntoView();
        if (result.payUrl) window.open(result.payUrl, '_blank', 'noopener');
        return;
      }
      // The session of the account page may be over since the page was opened.
      if (result.field === 'signin') {
        options.account = null;
        form.querySelector('[data-signed-in]').hidden = true;
        form.querySelector('[data-signin-needed]').hidden = false;
      }
      showError(result.error || 'Something went wrong. Please try again.');
    } catch {
      showError('The server could not be reached. Please try again.');
    } finally {
      submit.disabled = false;
      submit.textContent = t(submitText());
    }
  });

  // The back button can bring the page back as it was before the sign-in or a purchase.
  window.addEventListener('pageshow', (event) => { if (event.persisted) location.reload(); });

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
