'use strict';

// The account page: sign in with the login and password of the game, then see the characters, the statuses,
// the Discord link and the orders, and spend Mu Coins on services. The session is a cookie which scripts can't read;
// nothing is kept here.
(() => {
  const { language, georgian, georgianDate, page, number, t } = window.OldMuLocale;
  const { otherClasses } = window.OldMuClasses;
  const { choice, coins, element, kind, money, name: packageName, pictures, progress } = window.OldMuPackages;
  const locale = { en: 'en-US', ru: 'ru-RU', ka: 'ka-GE', es: 'es-ES' }[language];
  const views = ['loading', 'unavailable', 'signin', 'account'].map((name) => [name, document.querySelector(`[data-${name}]`)]);
  const account = document.querySelector('[data-account]');
  const signIn = document.getElementById('signin-form');
  const discord = document.getElementById('discord-form');
  const email = document.getElementById('email-form');
  const shop = document.getElementById('shop-form');
  const find = (name) => account.querySelector(`[data-${name}]`);
  // Which services are linked, as the page shows it.
  let linked = '';
  let telegramTimer = 0;
  // The shop: what is for sale, the Mu Coins of the account, and by their ids the orders which aren't done yet
  // or got done while the page is open.
  let services = [];
  let characters = [];
  let balance = 0;
  const openOrders = new Map();
  let openOrdersTimer = 0;
  let checkingOrders = false;
  // Stays the same when a purchase is sent again because there was no answer, so it can't cost twice.
  let requestId = null;

  const statusTexts = {
    pending: 'Waiting for the payment',
    paid: 'Paid, not delivered yet',
    delivered: 'Delivered',
    cancelled: 'Cancelled',
    expired: 'Expired',
  };

  function show(view) {
    views.forEach(([name, element]) => { element.hidden = name !== view; });
  }

  function showError(text) {
    const message = signIn.querySelector('[data-message]');
    message.textContent = text;
    message.className = text ? 'form-message error' : 'form-message';
  }

  function markField(form, name, error) {
    const field = form.querySelector(`[data-field="${name}"]`);
    const hint = field.querySelector('.hint');
    field.classList.toggle('invalid', !!error);
    hint.textContent = error ? t(error) : hint.dataset.hint;
  }

  const date = (value) => georgian
    ? georgianDate(value)
    : new Date(value).toLocaleDateString(locale, { year: 'numeric', month: 'long', day: 'numeric' });

  // The price in the list of orders: what was paid, or what came to the balance and went from it.
  function amountOf(order) {
    if (order.method === 'muCoin') return `−${coins(order.amount)}`;
    if (order.method === 'correction') return `${order.coins < 0 ? '−' : '+'}${coins(Math.abs(order.coins))}`;
    return money(order.amount, order.currency);
  }

  // VIP, Legend and the PvE buff are for the whole account, but orders which were paid with money name the character of the donor.
  const isForAccount = (order) => !!order.coins || (order.method === 'muCoin' && !order.backpacks && !order.newName && !order.newClass);
  const orderTitle = (order) => order.newName || order.newClass ? `${packageName(order)}: ${order.newName || t(order.newClass)}` : packageName(order);

  function cell(content, className = '') {
    const td = document.createElement('td');
    td.className = className;
    td.append(content);
    return td;
  }

  function fill(body, rows, emptyText) {
    const lines = rows.map((cells) => {
      const tr = document.createElement('tr');
      tr.append(...cells);
      return tr;
    });
    if (!lines.length) {
      const empty = cell(t(emptyText), 'empty');
      empty.colSpan = body.parentElement.querySelectorAll('th').length;
      const tr = document.createElement('tr');
      tr.append(empty);
      lines.push(tr);
    }
    body.replaceChildren(...lines);
  }

  function showStatus(name, status) {
    const value = account.querySelector(`[data-status-card="${name}"] [data-status-value]`);
    value.closest('[data-status-card]').hidden = !status;
    value.classList.toggle('on', !!status);
    if (!status) value.textContent = t('Not active');
    else if (status.permanent) value.textContent = t('Active without an end');
    else value.textContent = t('Active until {date}').replace('{date}', () => date(status.untilUtc));
  }

  // Only for the text of the button in the menu (site.js); like the session, it ends with the browser.
  function markSignedIn(signedIn) {
    document.cookie = `oldmu_signed_in=1; path=/; SameSite=Strict${signedIn ? '' : '; max-age=0'}`;
    document.querySelectorAll('[data-signin-text]').forEach((el) => { el.textContent = t(signedIn ? 'Account' : 'Sign in'); });
  }

  // A confirmed address only needs the form when the player wants another one.
  function showEmail({ address, confirmed, canConfirm }) {
    find('email-address').textContent = address || t('No address yet');
    find('email-address').classList.toggle('on', confirmed);
    find('email-state').textContent = t(confirmed
      ? 'Confirmed. If you forget your password, you get a new one with a letter to this address.'
      : 'Not confirmed yet. Without this, a forgotten password can\'t be recovered with a letter.');
    email.reset();
    email.email.value = confirmed ? '' : address;
    ['email', 'password'].forEach((name) => markField(email, name, null));
    email.hidden = confirmed || !canConfirm;
    find('email-change').hidden = !confirmed || !canConfirm;
    find('email-sent').hidden = true;
  }

  function showTownNotice(text, good = false) {
    find('town-notice').textContent = text;
    find('town-notice').classList.toggle('ok', good);
    find('town-notice').hidden = !text;
  }

  // The button of a character asks first; the answer is below, at the buttons of the question.
  function townButton(name) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'mini-btn';
    button.textContent = t('To Lorencia');
    button.setAttribute('aria-label', `${name}: ${button.textContent}`);
    button.addEventListener('click', () => {
      showTownNotice('');
      find('town-name').textContent = name;
      find('town-confirm').hidden = false;
      find('town-confirm').scrollIntoView({ block: 'nearest' });
      find('town-yes').focus({ preventScroll: true });
    });
    return button;
  }

  function hideCode() {
    discord.hidden = false;
    find('discord-code').hidden = true;
    find('code').textContent = '';
  }

  // Telegram: the link of the bot is valid for some minutes only, so it's shown after a press on the button.
  function hideTelegramSteps() {
    clearTimeout(telegramTimer);
    find('tg-link').hidden = false;
    find('tg-steps').hidden = true;
    find('tg-url').removeAttribute('href');
    find('tg-message').textContent = '';
  }

  function showMessagesNotice(text) {
    find('messages-notice').textContent = text;
    find('messages-notice').hidden = !text;
  }

  // The messages about the characters. Without a bot, the server says that Telegram isn't available.
  function showFarmSetup() {
    const enabled = account.querySelector('[data-service="telegram"][data-type="death"]').checked;
    find('farm-ready').hidden = !enabled;
    find('farm-setup').hidden = enabled;
    find('farm-settings').hidden = find('tg').hidden;
  }

  function showMessages({ telegram, discord: discordLink }) {
    hideTelegramSteps();
    showMessagesNotice('');
    find('tg').hidden = !telegram?.available;
    find('tg-linked').hidden = !telegram?.notifications;
    find('tg-unlinked').hidden = !!telegram?.notifications;
    find('dc-linked').hidden = !discordLink?.notifications;
    find('dc-unlinked').hidden = !!discordLink?.notifications;
    account.querySelectorAll('[data-service]').forEach((box) => {
      const notifications = box.dataset.service === 'telegram' ? telegram?.notifications : discordLink?.notifications;
      box.checked = !!notifications?.[box.dataset.type];
    });
    showFarmSetup();
    linked = linkState({ telegram, discord: discordLink });
  }

  const linkState = (data) => `${!!data.telegram?.notifications} ${!!data.discord}`;

  function showNotice(text, good = false) {
    find('notice').textContent = text;
    find('notice').classList.toggle('ok', good);
    find('notice').hidden = !text;
  }

  function showShopNotice(text) {
    find('shop-notice').textContent = text;
    find('shop-notice').hidden = !text;
  }

  const selectedService = () => services.find((service) => service.id === shop.querySelector('input[name="service"]:checked')?.value);

  // A character can get every class except its own one.
  function showClasses() {
    const chosen = shop.newClass.value;
    const names = otherClasses(characters.find(({ name }) => name === shop.character.value)?.characterClass);
    shop.newClass.replaceChildren(...names.map((name) => new Option(t(name), name)));
    if (names.includes(chosen)) shop.newClass.value = chosen;
  }

  // What the chosen service costs, and what it needs: a character, or also a new name or class for it.
  function updateCheckout() {
    const service = selectedService();
    find('checkout').hidden = !service;
    if (!service) return;

    const forCharacter = service.backpacks > 0 || service.nameChange || service.classChange;
    const enough = service.price <= balance;
    shop.querySelector('[data-field="character"]').hidden = !forCharacter;
    shop.querySelector('[data-field="newName"]').hidden = !service.nameChange;
    shop.querySelector('[data-field="newClass"]').hidden = !service.classChange;
    showClasses();
    find('summary').textContent = service.classChange ? `${packageName(service)}: ${shop.character.value} → ${shop.newClass.selectedOptions[0]?.text ?? ''}`
      : forCharacter ? packageName(service) : `${packageName(service)} · ${t('for the whole account')}`;
    find('summary-coins').textContent = t(enough
      ? 'After this purchase you still have {rest}.'
      : 'You need {missing} more for this.')
      .replace('{rest}', () => coins(balance - service.price))
      .replace('{missing}', () => coins(service.price - balance));
    const button = shop.querySelector('[data-submit]');
    button.textContent = t('Buy for {price}').replace('{price}', () => coins(service.price));
    button.hidden = !enough;
    find('more').hidden = enough;
  }

  function serviceChoice(service) {
    const text = element('span', 'choice-text');
    text.append(element('b', '', packageName(service)), element('span', 'price', coins(service.price)));
    const label = choice('service', service.id, false, [pictures(service), text]);
    label.classList.add(`choice-${kind(service)}`);
    return label;
  }

  const catalog = shop.querySelector('.catalog');
  const filters = catalog.querySelector('.catalog-filters');
  const groups = [...catalog.querySelectorAll('[data-kinds]')];
  const offers = document.getElementById('offers');
  let openKind = '';

  function offersFor(key) {
    const days = { vip: 'vipDays', legend: 'legendDays', pve: 'pveDays' };
    return services.filter((item) => kind(item) === key || (kind(item) === 'both' && item[days[key]]));
  }

  function selectGroup(selected) {
    for (const button of filters.children) button.setAttribute('aria-pressed', String(button === selected));
    for (const group of groups) {
      group.hidden = !group.querySelector('[data-kind]:not([hidden])')
        || (!!selected.dataset.filter && selected.dataset.filter !== group.dataset.kinds);
    }
  }

  // Only the visible offers belong to the purchase form. Switching services clears the previous purchase.
  function openOffers(key, chosen) {
    const items = offersFor(key);
    openKind = items.length ? key : '';
    for (const row of catalog.querySelectorAll('[data-kind]')) {
      const expanded = row.dataset.kind === openKind;
      row.setAttribute('aria-expanded', String(expanded));
      if (expanded) {
        find('offer-title').textContent = row.querySelector('strong').textContent;
        if (row.nextElementSibling !== offers) row.after(offers);
      }
    }
    offers.hidden = !openKind;
    find('offer-info').href = page('/donate#service-' + openKind);
    find('services').replaceChildren(...items.map(serviceChoice));
    const input = [...shop.querySelectorAll('input[name="service"]')].find((i) => i.value === chosen);
    if (input) input.checked = true;
    updateCheckout();
  }

  function chooseKind(key) {
    requestId = null;
    showShopNotice('');
    for (const field of ['character', 'newName', 'newClass']) markField(shop, field, null);
    openOffers(key);
    if (openKind && offers.getBoundingClientRect().bottom > innerHeight) {
      offers.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    }
  }

  for (const group of groups) {
    const filter = element('button', '', group.querySelector('h2').textContent);
    filter.type = 'button';
    filter.dataset.filter = group.dataset.kinds;
    filters.append(filter);
  }

  filters.addEventListener('click', (event) => {
    const filter = event.target.closest('button');
    if (!filter) return;
    selectGroup(filter);
    if (openKind && filter.dataset.filter && !filter.dataset.filter.split(' ').includes(openKind)) chooseKind('');
  });

  catalog.addEventListener('click', (event) => {
    const row = event.target.closest('[data-kind]');
    if (!row) return;
    const key = row.dataset.kind;
    if (row.dataset.owned === 'true') {
      if (key === 'farm') document.getElementById('farm-return').scrollIntoView();
      else location.href = page('/donate#service-' + key);
      return;
    }
    chooseKind(key === openKind ? '' : key);
  });

  for (const link of account.querySelectorAll('[data-status-card] a[href="#shop"], [data-farm-offer]')) {
    link.addEventListener('click', (event) => {
      const key = link.closest('[data-status-card]')?.dataset.statusCard || 'farm';
      if (!offersFor(key).length) return;
      event.preventDefault();
      selectGroup(filters.firstElementChild);
      chooseKind(key);
      offers.scrollIntoView({ block: 'center' });
    });
  }

  function renderCatalog(data) {
    const owned = { vault: data.isVaultExtended, farm: data.hasFarmReturn };
    for (const row of catalog.querySelectorAll('[data-kind]')) {
      const key = row.dataset.kind;
      const items = offersFor(key);
      row.hidden = !items.length && !owned[key];
      row.dataset.owned = String(!!owned[key]);
      if (row.hidden) continue;
      const min = items.length ? Math.min(...items.map((item) => item.price)) : 0;
      const price = number(min);
      row.querySelector('.catalog-price span').textContent = owned[key] ? catalog.dataset.unlocked
        : items.some((item) => item.price > min)
          ? window.OldMuLocale.pick({ en: 'From ' + price, ka: price + '-დან', ru: 'От ' + price, es: 'Desde ' + price })
          : price;
    }
    for (const filter of filters.querySelectorAll('[data-filter]')) {
      filter.hidden = !groups.find((group) => group.dataset.kinds === filter.dataset.filter).querySelector('[data-kind]:not([hidden])');
    }
    selectGroup(filters.querySelector('[aria-pressed="true"]:not([hidden])') || filters.firstElementChild);
    find('farm-on').hidden = !data.hasFarmReturn;
    find('farm-trial').hidden = !!data.hasFarmReturn;
    find('farm-offer').hidden = !offersFor('farm').length;
  }

  function showBalance(value) {
    balance = value;
    find('coins').textContent = coins(balance);
    updateCheckout();
  }

  // Keeps what the player is choosing when the page loads the account again.
  function showShop(data) {
    const chosen = selectedService()?.id;
    const character = shop.character.value;
    // An account needs these only once.
    services = data.services.filter((service) => !(service.vaultExpansion && data.account.isVaultExtended) && !(service.farmReturn && data.account.hasFarmReturn));
    characters = data.account.characters;
    renderCatalog(data.account);
    openOffers(openKind, chosen);
    shop.character.replaceChildren(...characters.map(({ name }) => new Option(name)));
    if (characters.some(({ name }) => name === character)) shop.character.value = character;
    shop.hidden = !services.length;
    find('shop-empty').hidden = !!services.length;
    showBalance(data.coins);
  }

  // The purchases which wait for the logout, and what became of them. An order which waits for its payment is in the
  // list below only; when its Mu Coins arrive, it's here, too.
  function showOpenOrders() {
    const shown = [...openOrders.values()].filter((order) => order.status !== 'pending');
    find('purchases').replaceChildren(...shown.map((order) => {
      const line = element('div', 'coin-purchase');
      line.append(element('b', '', isForAccount(order) || order.newName ? orderTitle(order) : `${orderTitle(order)} · ${order.character}`), progress(order));
      return line;
    }));
    find('purchases').hidden = !shown.length;
    find('purchases-kick').hidden = !shown.some((order) => order.waitingForLogout);
  }

  function planCheck(delay) {
    const isOpen = (status) => [...openOrders.values()].some((order) => order.status === status);
    clearTimeout(openOrdersTimer);
    if (isOpen('paid')) openOrdersTimer = setTimeout(checkOpenOrders, delay ?? 4000);
    else if (isOpen('pending')) openOrdersTimer = setTimeout(checkOpenOrders, 5000);
  }

  async function checkOpenOrders() {
    if (checkingOrders) return;
    checkingOrders = true;
    let done = false;
    let changed = false;
    for (const [id, before] of [...openOrders]) {
      if (before.status !== 'pending' && before.status !== 'paid') continue;
      try {
        const response = await fetch(`/api/donate/orders/${encodeURIComponent(id)}`, { cache: 'no-store' });
        const order = response.ok ? await response.json() : before;
        // The player may have signed out in the meantime.
        if (!openOrders.has(id)) continue;
        done ||= order.status !== before.status;
        changed ||= done || order.waitingForLogout !== before.waitingForLogout;
        if (order.coins && ['cancelled', 'expired'].includes(order.status)) openOrders.delete(id);
        else openOrders.set(id, order);
      } catch {
        // The next try comes by itself.
      }
    }

    checkingOrders = false;
    if (done && !account.hidden) await load();
    if (changed) showOpenOrders();
    planCheck();
  }

  function render(data) {
    // The donation page sent the player here to sign in, because Mu Coins go to an account.
    if (new URLSearchParams(location.search).get('for') === 'donate') {
      markSignedIn(true);
      location.replace(page('/donate'));
      return;
    }

    const { orders } = data;
    showAccount(data.account);
    showShop(data);
    const recently = Date.now() - 3 * 24 * 3600000;
    const added = orders.filter((order) => !openOrders.has(order.id)
      && (order.method === 'muCoin' ? order.status === 'paid' : order.coins && order.status === 'pending' && new Date(order.createdUtc) > recently));
    added.forEach((order) => openOrders.set(order.id, order));
    if (added.length) checkOpenOrders();

    fill(find('orders'), orders.map((order) => {
      const link = document.createElement('a');
      link.href = `${page('/donate')}?order=${encodeURIComponent(order.id)}`;
      link.textContent = order.code;
      const returned = order.method === 'muCoin' && order.status === 'cancelled';
      return [
        cell(date(order.createdUtc)),
        cell(link),
        cell(orderTitle(order)),
        cell(isForAccount(order) ? t('Account') : order.character),
        cell(amountOf(order), 'num'),
        cell(t(returned ? 'Cancelled, Mu Coins returned' : statusTexts[order.status] || 'Being checked'), order.status === 'delivered' ? 'delivered' : ''),
      ];
    }), 'There are no orders of this account yet.');
    markSignedIn(true);
    const first = account.hidden;
    show('account');
    if (first && location.hash === '#shop') document.getElementById('shop').scrollIntoView();
  }

  function showAccount(data) {

    find('login').textContent = data.loginName;
    find('registered').textContent = date(data.registeredUtc);
    find('online').hidden = !data.online;
    find('kick-confirm').hidden = true;
    find('town-confirm').hidden = true;
    showTownNotice('');
    const notice = { Banned: 'This account is banned.', TemporarilyBanned: 'This account is banned for some time.' }[data.state];
    showNotice(notice ? t(notice) : '');
    showEmail(data.eMail);
    showStatus('vip', data.vip);
    showStatus('legend', data.legend);
    showStatus('pve', data.pveBuff);
    showStatus('vault', data.isVaultExtended && { permanent: true });
    showStatus('farm', data.hasFarmReturn && { permanent: true });
    find('no-active').hidden = !!account.querySelector('[data-status-card]:not([hidden])');

    hideCode();
    find('discord-linked').hidden = !data.discord;
    find('discord-unlinked').hidden = !!data.discord;
    find('discord-user').textContent = data.discord
      ? t('Linked to {name}').replace('{name}', () => data.discord.userName || data.discord.characterName || 'Discord')
      : '';

    showMessages(data);

    fill(find('characters'), data.characters.map((character) => [
      cell(character.name),
      cell(t(character.characterClass || '')),
      cell(number(character.level), 'num'),
      cell(number(character.resets), 'num'),
      cell(townButton(character.name), 'num'),
    ]), 'There are no characters on this account yet.');
  }

  // Takes the data of the last player off the page, so the next one at the same computer doesn't find it.
  function showSignIn(text = '') {
    account.querySelectorAll('tbody').forEach((body) => body.replaceChildren());
    find('login').textContent = '';
    find('discord-user').textContent = '';
    find('town-name').textContent = '';
    showTownNotice('');
    showEmail({ address: '', confirmed: false, canConfirm: false });
    hideCode();
    showMessages({});
    openOrders.clear();
    showOpenOrders();
    shop.reset();
    selectGroup(filters.firstElementChild);
    showShopNotice('');
    showShop({ account: { characters: [] }, services: [], coins: 0 });
    discord.reset();
    markSignedIn(false);
    signIn.password.value = '';
    showError(text);
    show('signin');
  }

  function showUnavailable(text) {
    document.querySelector('[data-unavailable-text]').textContent = text;
    show('unavailable');
  }

  const post = (path, body) => fetch(`/api/account/${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });

  async function load() {
    try {
      const response = await fetch('/api/account/me', { cache: 'no-store' });
      const result = await response.json().catch(() => ({}));
      if (response.ok) render(result);
      else if (response.status === 401) showSignIn(result.error ? t(result.error) : '');
      else showUnavailable(t(result.error || 'Something went wrong. Please try again.'));
    } catch {
      showUnavailable(t('The server could not be reached. Please try again.'));
    }
  }

  // Sends a form with its button locked. Returns the answer, or null when there was none.
  async function submit(form, path, body) {
    const button = form.querySelector('[data-submit]');
    const label = button.textContent;
    button.disabled = true;
    button.textContent = t('Please wait…');
    try {
      const response = await post(path, body);
      return { response, result: await response.json().catch(() => ({})) };
    } catch {
      return null;
    } finally {
      button.disabled = false;
      button.textContent = label;
    }
  }

  signIn.addEventListener('submit', async (event) => {
    event.preventDefault();
    showError('');
    const login = signIn.login.value.trim();
    const password = signIn.password.value;
    markField(signIn, 'login', login ? null : 'Enter your login.');
    markField(signIn, 'password', password ? null : 'Enter your password.');
    if (!login || !password) {
      (login ? signIn.password : signIn.login).focus();
      return;
    }

    const answer = await submit(signIn, 'login', { login, password });
    if (answer?.response.ok) {
      signIn.password.value = '';
      show('loading');
      await load();
      return;
    }

    showError(t(answer ? answer.result.error || 'Something went wrong. Please try again.' : 'The server could not be reached. Please try again.'));
    const field = answer?.result.field;
    if (field) {
      markField(signIn, field, answer.result.error);
      signIn[field].focus();
    }
  });

  discord.addEventListener('submit', async (event) => {
    event.preventDefault();
    const password = discord.password.value;
    markField(discord, 'password', password ? null : 'Enter your password.');
    if (!password) {
      discord.password.focus();
      return;
    }

    const answer = await submit(discord, 'discord-code', { password });
    discord.password.value = '';
    if (answer?.response.status === 401) {
      showSignIn(t('Your session is over. Sign in again.'));
      return;
    }

    if (!answer?.response.ok) {
      markField(discord, 'password', answer ? answer.result.error || 'Something went wrong. Please try again.' : 'The server could not be reached. Please try again.');
      return;
    }

    find('code').textContent = answer.result.code;
    find('code-valid').textContent = t('The code is valid for {minutes} minutes and works once.').replace('{minutes}', answer.result.minutes);
    discord.hidden = true;
    find('discord-code').hidden = false;
  });

  find('email-change').addEventListener('click', () => {
    find('email-change').hidden = true;
    find('email-sent').hidden = true;
    email.hidden = false;
    email.email.focus();
  });

  email.addEventListener('submit', async (event) => {
    event.preventDefault();
    const address = email.email.value.trim();
    const password = email.password.value;
    const wrongAddress = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(address) ? null : 'Enter a valid e-mail address.';
    markField(email, 'email', wrongAddress);
    markField(email, 'password', password ? null : 'Enter your password.');
    if (wrongAddress || !password) {
      (wrongAddress ? email.email : email.password).focus();
      return;
    }

    const answer = await submit(email, 'email', { email: address, password, language });
    email.password.value = '';
    if (answer?.response.status === 401) {
      showSignIn(t('Your session is over. Sign in again.'));
      return;
    }

    if (!answer?.response.ok) {
      markField(email, answer?.result.field || 'password', answer ? answer.result.error || 'Something went wrong. Please try again.' : 'The server could not be reached. Please try again.');
      return;
    }

    if (answer.result.confirmed) {
      load();
      return;
    }

    find('email-sent').textContent = t('We\'ve sent a letter to {email}. Open it and confirm the address within 3 days.').replace('{email}', () => answer.result.email);
    find('email-sent').hidden = false;
    email.hidden = true;
  });

  shop.addEventListener('change', () => {
    requestId = null;
    updateCheckout();
    // Keep the purchase action in view on small screens.
    find('checkout').scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  });
  shop.addEventListener('input', () => ['character', 'newName', 'newClass'].forEach((name) => markField(shop, name, null)));
  shop.addEventListener('submit', async (event) => {
    event.preventDefault();
    const service = selectedService();
    if (!service || service.price > balance) return;
    showShopNotice('');
    const newName = shop.newName.value.trim();
    if (service.nameChange && !/^[A-Za-z0-9]{3,10}$/.test(newName)) {
      markField(shop, 'newName', 'The name must have 3 to 10 letters (a-z) or digits.');
      shop.newName.focus();
      return;
    }

    requestId ??= crypto.randomUUID();
    const purchase = { package: service.id, price: service.price, character: shop.character.value, newName: service.nameChange ? newName : null, newClass: service.classChange ? shop.newClass.value : null, requestId };
    const controls = [...shop.elements];
    controls.forEach((control) => { control.disabled = true; });
    shop.querySelector('[data-submit]').textContent = t('Please wait…');
    const answer = await send('purchases', purchase);
    controls.forEach((control) => { control.disabled = false; });
    updateCheckout();
    if (!answer) return;
    if (answer.status > 0 && answer.status < 500) requestId = null;
    if (!answer.ok) {
      const { field } = answer.result;
      if (['character', 'newName', 'newClass'].includes(field)) {
        markField(shop, field, answer.result.error);
        shop[field].focus();
        return;
      }

      showShopNotice(errorOf(answer));
      return;
    }

    const { order } = answer.result;
    openOrders.set(order.id, order);
    shop.reset();
    showBalance(answer.result.coins);
    showOpenOrders();
    // Without anybody in the game the service is there at once.
    planCheck(1500);
    find('purchases').scrollIntoView({ block: 'nearest' });
  });

  // Logs the account out of the game, e.g. when it's still in the game on another computer.
  function askForKick() {
    showNotice('');
    find('kick-confirm').hidden = false;
    find('kick-yes').focus();
  }
  find('kick').addEventListener('click', askForKick);
  find('purchases-kick').addEventListener('click', askForKick);
  find('kick-no').addEventListener('click', () => {
    find('kick-confirm').hidden = true;
    find('kick').focus();
  });
  find('kick-yes').addEventListener('click', async () => {
    const buttons = [find('kick'), find('kick-yes'), find('kick-no')];
    buttons.forEach((button) => { button.disabled = true; });
    let answer = null;
    try {
      const response = await post('game-logout', {});
      answer = { response, result: await response.json().catch(() => ({})) };
    } catch {
      // Below: there is no answer.
    }
    buttons.forEach((button) => { button.disabled = false; });
    if (answer?.response.status === 401) {
      showSignIn(t('Your session is over. Sign in again.'));
      return;
    }

    find('kick-confirm').hidden = true;
    if (!answer?.response.ok) {
      showNotice(t(answer ? answer.result.error || 'Something went wrong. Please try again.' : 'The server could not be reached. Please try again.'));
      return;
    }

    // Shows what the game saved at the logout.
    await load();
    if (answer.result.loggedOut) {
      // The save may still have been running, then the account still counted as online.
      find('online').hidden = true;
      showNotice(t('Your account left the game, the progress is saved.'), true);
    } else if (find('online').hidden) {
      showNotice(t('Your account isn\'t in the game anymore.'), true);
    } else {
      showNotice(t('Something went wrong. Please try again.'));
    }
  });

  // Moves a character to Lorencia, e.g. when it's stuck.
  find('town-no').addEventListener('click', () => { find('town-confirm').hidden = true; });
  find('town-yes').addEventListener('click', async () => {
    const name = find('town-name').textContent;
    const buttons = [find('town-yes'), find('town-no'), ...find('characters').querySelectorAll('button')];
    buttons.forEach((button) => { button.disabled = true; });
    let answer = null;
    try {
      const response = await post('character-to-town', { character: name });
      answer = { response, result: await response.json().catch(() => ({})) };
    } catch {
      // Below: there is no answer.
    }
    buttons.forEach((button) => { button.disabled = false; });
    if (answer?.response.status === 401) {
      showSignIn(t('Your session is over. Sign in again.'));
      return;
    }

    find('town-confirm').hidden = true;
    if (!answer?.response.ok) {
      showTownNotice(t(answer ? answer.result.error || 'Something went wrong. Please try again.' : 'The server could not be reached. Please try again.'));
      return;
    }

    const { status } = answer.result;
    const text = {
      moved: '{name} is in Lorencia now.',
      moved_offline: '{name} is in Lorencia. You\'ll see it at the next login.',
      busy: '{name} can\'t leave its place right now: it\'s dead, in an event, a duel or a trade, or a window with an NPC is open. Finish this, or disconnect from the game at the top of this page, then try again.',
      other_character: 'Your account is in the game, but not with {name}. Disconnect from the game at the top of this page, then try again.',
    }[status];
    if (status === 'moved_offline') {
      // An offline session of the account ended with this.
      await load();
      find('online').hidden = true;
    }

    showTownNotice(text ? t(text).replace('{name}', () => name) : t('Something went wrong. Please try again.'), !!status?.startsWith('moved'));
  });

  // The answer of a button which needs no form. Returns null when the session is over; the page shows it then.
  async function send(path, body) {
    let answer = { status: 0, ok: false, result: { error: 'The server could not be reached. Please try again.' } };
    try {
      const response = await post(path, body);
      if (response.status === 401) {
        showSignIn(t('Your session is over. Sign in again.'));
        return null;
      }

      answer = { status: response.status, ok: response.ok, result: await response.json().catch(() => ({})) };
    } catch {
      // The answer above says it.
    }
    return answer;
  }

  const errorOf = (answer) => t(answer.result.error || 'Something went wrong. Please try again.');

  find('tg-link').addEventListener('click', async () => {
    const button = find('tg-link');
    showMessagesNotice('');
    button.disabled = true;
    const answer = await send('telegram-link', { language });
    button.disabled = false;
    if (!answer) return;
    if (!answer.ok || !answer.result.url?.startsWith('https://t.me/')) {
      showMessagesNotice(errorOf(answer));
      return;
    }

    const { url, bot, message, minutes } = answer.result;
    find('tg-url').href = url;
    find('tg-bot').textContent = `@${bot}`;
    find('tg-message').textContent = message;
    find('tg-valid').textContent = t('The code is valid for {minutes} minutes and works once.').replace('{minutes}', minutes);
    button.hidden = true;
    find('tg-steps').hidden = false;
    find('tg-url').focus();
    telegramTimer = setTimeout(hideTelegramSteps, minutes * 60000);
  });

  find('tg-unlink').addEventListener('click', async () => {
    const button = find('tg-unlink');
    button.disabled = true;
    const answer = await send('telegram-unlink', {});
    button.disabled = false;
    if (!answer) return;
    if (answer.ok) await load();
    else showMessagesNotice(errorOf(answer));
  });

  account.querySelectorAll('[data-service]').forEach((box) => {
    box.addEventListener('change', async () => {
      showMessagesNotice('');
      box.disabled = true;
      const { service, type } = box.dataset;
      const answer = await send('notifications', { service, type, enabled: box.checked });
      box.disabled = false;
      if (answer?.ok) showFarmSetup();
      if (!answer || answer.ok) return;

      // It may have been unlinked in the meantime, e.g. in Telegram, so the page asks again what is on.
      await load();
      showMessagesNotice(errorOf(answer));
    });
  });

  // While a code is shown, the page looks whether the player used it in Telegram or Discord.
  let checking = false;
  async function checkLinks() {
    if (checking || document.hidden || account.hidden || (find('tg-steps').hidden && find('discord-code').hidden)) return;
    checking = true;
    try {
      const response = await fetch('/api/account/me', { cache: 'no-store' });
      if (response.ok) {
        const result = await response.json();
        if (linkState(result.account) !== linked) render(result);
      }
    } catch {
      // The next try comes by itself.
    } finally {
      checking = false;
    }
  }
  setInterval(checkLinks, 20000);
  window.addEventListener('focus', checkLinks);
  document.addEventListener('visibilitychange', checkLinks);
  document.addEventListener('visibilitychange', () => { if (!document.hidden && openOrders.size) checkOpenOrders(); });

  function addCopy(button, source) {
    button.textContent = t('Copy');
    button.addEventListener('click', async () => {
      try {
        await navigator.clipboard.writeText(source.textContent);
        button.textContent = t('Copied!');
        setTimeout(() => { button.textContent = t('Copy'); }, 1800);
      } catch {
        // Without the clipboard the code can still be typed.
      }
    });
  }
  addCopy(find('copy'), find('code'));
  addCopy(find('tg-copy'), find('tg-message'));

  find('logout').addEventListener('click', async () => {
    try {
      const response = await post('logout', {});
      // 401: the session was over already.
      if (response.ok || response.status === 401) {
        showSignIn();
        return;
      }
    } catch {
      // Below: the cookie is still there, so don't look signed out.
    }
    showNotice(t('The server could not be reached. Please try again.'));
  });

  document.querySelector('[data-retry]').addEventListener('click', () => {
    show('loading');
    load();
  });

  // The back button can bring the page back as it was, also after signing out in another tab.
  window.addEventListener('pageshow', (event) => { if (event.persisted) load(); });
  load();
})();
