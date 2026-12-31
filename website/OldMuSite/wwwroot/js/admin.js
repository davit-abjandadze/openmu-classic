'use strict';

// The admin page of the donations: confirm bank transfers, look after problems and the Mu Coins of the players,
// edit the packages, services, accounts and methods.
(() => {
  const loginForm = document.querySelector('[data-login]');
  const adminBox = document.querySelector('[data-admin]');
  const message = document.querySelector('[data-message]');
  const ordersBody = document.querySelector('[data-orders]');
  const counts = document.querySelector('[data-counts]');
  const statusFilter = document.querySelector('[data-status-filter]');
  const search = document.querySelector('[data-search]');
  const settingsForm = document.querySelector('[data-settings]');
  const coinPackagesBody = document.querySelector('[data-coin-packages]');
  const packagesBody = document.querySelector('[data-packages]');
  const logout = document.querySelector('[data-logout]');
  let refreshTimer = null;
  let searchTimer = null;

  const statusNames = {
    Pending: 'გადახდას ელოდება',
    Paid: 'გადახდილია, იცემა',
    Delivered: 'ჩაირიცხა',
    Failed: 'ვერ ჩაირიცხა',
    Uncertain: 'შესამოწმებელი',
    Expired: 'ვადაგასული',
    Cancelled: 'გაუქმებული',
  };
  const methodNames = { Bog: 'BOG', CryptoBot: 'CryptoBot', NowPayments: 'NOWPayments', PayPal: 'PayPal', LavaTop: 'lava.top', MuCoin: 'ბალანსიდან', Correction: 'გასწორება' };
  const isCrypto = (method) => method === 'CryptoBot' || method === 'NowPayments';
  const actions = {
    Pending: [['confirm', 'თანხა ჩამოვიდა', 'ok'], ['cancel', 'გაუქმება', 'bad']],
    Expired: [['confirm', 'თანხა ჩამოვიდა', 'ok'], ['cancel', 'გაუქმება', 'bad']],
    Paid: [['cancel', 'გაუქმება', 'bad']],
    Failed: [['retry', 'ხელახლა ცდა', ''], ['cancel', 'გაუქმება', 'bad']],
    Uncertain: [['delivered', 'ჩაირიცხა (შევამოწმე)', 'ok'], ['retry', 'ხელახლა გაგზავნა', '']],
  };

  const date = (value) => value ? new Intl.DateTimeFormat('ka-GE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value)) : '';
  // MUC: the Mu Coins which a service costs.
  const money = (amount, currency) => `${Number(amount).toLocaleString('en-US', { maximumFractionDigits: 2 })} ${currency === 'MUC' ? 'Mu Coin' : currency}`;

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined && text !== null) node.textContent = text;
    return node;
  }

  function cell(main, ...smalls) {
    const td = element('td', '', main);
    smalls.filter(Boolean).forEach((s) => td.append(typeof s === 'string' ? element('small', '', s) : s));
    return td;
  }

  function showMessage(text, ok) {
    message.textContent = text || '';
    message.className = text ? `form-message ${ok ? 'ok' : 'error'}` : 'form-message';
  }

  async function api(path, options = {}) {
    const response = await fetch(path, {
      cache: 'no-store',
      ...options,
      headers: options.body ? { 'Content-Type': 'application/json' } : undefined,
    });
    if (response.status === 401) {
      showLogin();
      throw new Error('შესვლა საჭიროა.');
    }
    const result = await response.json().catch(() => ({}));
    if (!response.ok) throw new Error(result.error || `შეცდომა ${response.status}`);
    return result;
  }

  function showLogin() {
    clearInterval(refreshTimer);
    adminBox.hidden = true;
    logout.hidden = true;
    loginForm.hidden = false;
    loginForm.password.focus();
  }

  function showAdmin() {
    loginForm.hidden = true;
    adminBox.hidden = false;
    logout.hidden = false;
    clearInterval(refreshTimer);
    refreshTimer = setInterval(() => {
      if (document.hidden) return;
      if (!document.querySelector('[data-panel="orders"]').hidden) loadOrders();
      loadSupport();
    }, 15000);
  }

  // What an order gives: Mu Coins, another name or class, Magic Backpacks, a larger vault, the farm return, or days of VIP, Legend and the PvE buff.
  const contents = (order) => order.coins
    ? money(order.coins, 'MUC')
    : order.newName
    ? `სახელის შეცვლა → ${order.newName}`
    : order.newClass
    ? `კლასის ცვლილება → ${order.newClass}`
    : order.backpacks
    ? `${order.backpacks} Magic Backpack`
    : order.vaultExpansion
    ? 'საწყობის გაფართოება'
    : order.farmReturn
    ? 'ფარმზე დაბრუნება'
    : [order.vipDays && `${order.vipDays} დღე VIP`, order.legendDays && `${order.legendDays} დღე Legend`, order.pveDays && `${order.pveDays} დღე PvE ბუფი`].filter(Boolean).join(' + ');

  async function runAction(order, action) {
    const reward = order.backpacks ? `${order.character}-ს ${contents(order)}` : `${order.character}-ის ანგარიშს ${contents(order)}`;
    const effect = order.coins ? `ანგარიშს ${order.loginName} მაშინვე დაერიცხება ${contents(order)}.` : order.newName ? `${order.character}-ს ახალი სახელი დაერქმევა: ${order.newName}.` : order.newClass ? `${order.character}-ს კლასი შეეცვლება: ${order.newClass}.` : `${reward} ჩაერიცხება.`;
    const seen = isCrypto(order.method)
      ? `${methodNames[order.method]}-ის კაბინეტში ნამდვილად ჩანს ${money(order.amount, order.currency)}-ის გადახდა შეკვეთაზე ${order.code}?`
      : order.method === 'PayPal'
        ? `PayPal-ში ნამდვილად ჩანს ${money(order.amount, order.currency)} შენიშვნით ${order.code}? წერილს ნუ ენდობი, თვითონ PayPal-ში შედი და ნახე.`
        : order.method === 'LavaTop'
        ? `lava.top-ის კაბინეტში ნამდვილად ჩანს ${money(order.amount, order.currency)} კომენტარით ${order.code}?`
        : `ბანკში ნამდვილად ჩანს ${money(order.amount, order.currency)} დანიშნულებით ${order.code}?`;
    if (action === 'confirm' && !confirm(`${seen}\n\nამის შემდეგ ${effect}`)) return;
    const refund = order.method === 'MuCoin' ? ` ${money(order.amount, order.currency)} ანგარიშს ${order.loginName} დაუბრუნდება.` : '';
    if (action === 'cancel' && !confirm(`გავაუქმო შეკვეთა ${order.code}? არაფერი ჩაირიცხება.${refund}`)) return;
    if (action === 'delivered' && !confirm(`${contents(order)} ნამდვილად ჩაირიცხა (შეამოწმე ადმინ პანელში)? შეკვეთა ${order.code} მოინიშნება ჩარიცხულად ხელახლა გაგზავნის გარეშე.`)) return;
    try {
      await api(`/api/admin/orders/${order.id}/${action}`, { method: 'POST' });
      showMessage(`${order.code}: შესრულდა.`, true);
    } catch (error) {
      showMessage(error.message);
    }
    loadOrders();
    if (action === 'confirm' || action === 'retry') setTimeout(loadOrders, 4000);
  }

  function renderOrders(result) {
    counts.replaceChildren();
    counts.append('სულ ', element('b', '', result.total), ' · დასადასტურებელი გადარიცხვა: ', element('b', '', result.waiting), ' · პრობლემური: ', element('b', '', result.problems));
    if (!result.orders.length) {
      const td = element('td', 'empty', 'შეკვეთები არ არის.');
      td.colSpan = 7;
      const tr = element('tr');
      tr.append(td);
      ordersBody.replaceChildren(tr);
      return;
    }

    ordersBody.replaceChildren(...result.orders.map((order) => {
      const tr = element('tr');
      const code = cell('', order.lastError && element('small', 'error', order.lastError), order.note);
      code.prepend(element('span', 'code', order.code));
      const status = element('td', 'nowrap');
      status.append(element('span', `badge ${order.status.toLowerCase()}`, statusNames[order.status] || order.status));
      if (order.vipUntilUtc) status.append(element('small', '', `VIP ${date(order.vipUntilUtc)}-მდე`));
      if (order.legendUntilUtc) status.append(element('small', '', `Legend ${date(order.legendUntilUtc)}-მდე`));
      if (order.pveUntilUtc) status.append(element('small', '', `PvE ბუფი ${date(order.pveUntilUtc)}-მდე`));
      if (order.inventoryExtensions != null) status.append(element('small', '', `ინვენტარის გაფართოება: ${order.inventoryExtensions}/4`));
      const buttons = element('td');
      const box = element('div', 'actions');
      (actions[order.status] || []).forEach(([action, label, kind]) => {
        const button = element('button', `mini-btn ${kind}`, label);
        button.type = 'button';
        button.addEventListener('click', () => runAction(order, action));
        box.append(button);
      });
      buttons.append(box);
      tr.append(
        code,
        cell(date(order.createdUtc), order.paidUtc && `გადახდა: ${date(order.paidUtc)}`),
        order.character ? cell(order.character, order.loginName && `ანგარიში: ${order.loginName}`) : cell(order.loginName, 'ანგარიში'),
        cell(order.packageName, contents(order)),
        cell(order.method === 'Correction' ? '–' : money(order.amount, order.currency), methodNames[order.method] || order.method, order.paymentStatus && `გადახდის სტატუსი: ${order.paymentStatus}`),
        status,
        buttons,
      );
      return tr;
    }));
  }

  async function loadOrders() {
    const query = new URLSearchParams();
    if (statusFilter.value) query.set('status', statusFilter.value);
    if (search.value.trim()) query.set('search', search.value.trim());
    try {
      renderOrders(await api(`/api/admin/orders?${query}`));
      showAdmin();
    } catch (error) {
      if (!loginForm.hidden) return;
      showMessage(error.message);
    }
  }

  // ---------- settings ----------

  // One row of the Mu Coin packages, or else of the services.
  function packageRow(p) {
    const tr = element('tr');
    const input = (name, value, type = 'text') => {
      const td = element('td');
      const field = element('input', 'admin-input');
      field.name = name;
      field.type = type;
      if (type === 'checkbox') field.checked = value;
      else field.value = value ?? '';
      if (type === 'number') { field.min = '0'; field.step = ['priceGel', 'priceUsd', 'priceRub'].includes(name) ? '0.01' : '1'; }
      td.append(field);
      return td;
    };
    const remove = element('button', 'mini-btn bad', 'წაშლა');
    remove.type = 'button';
    remove.addEventListener('click', () => tr.remove());
    // The pages show the packages and services in the order of the rows.
    const move = (arrow, label, action) => {
      const button = element('button', 'mini-btn', arrow);
      button.type = 'button';
      button.title = label;
      button.setAttribute('aria-label', label);
      button.addEventListener('click', () => {
        action();
        button.focus();
      });
      return button;
    };
    const last = element('td', 'nowrap');
    last.append(
      move('↑', 'ზემოთ', () => tr.previousElementSibling?.before(tr)), ' ',
      move('↓', 'ქვემოთ', () => tr.nextElementSibling?.after(tr)), ' ',
      remove,
    );
    tr.append(
      input('id', p.id),
      input('name', p.name),
      ...(p.coins > 0 ? [
        input('coins', p.coins, 'number'),
        input('priceGel', p.priceGel, 'number'),
        input('priceUsd', p.priceUsd, 'number'),
        input('priceRub', p.priceRub, 'number'),
      ] : [
        input('vipDays', p.vipDays, 'number'),
        input('legendDays', p.legendDays, 'number'),
        input('pveDays', p.pveDays, 'number'),
        input('backpacks', p.backpacks, 'number'),
        input('vaultExpansion', p.vaultExpansion, 'checkbox'),
        input('farmReturn', p.farmReturn, 'checkbox'),
        input('nameChange', p.nameChange, 'checkbox'),
        input('classChange', p.classChange, 'checkbox'),
        input('priceCoins', p.priceCoins, 'number'),
      ]),
      input('active', p.active, 'checkbox'),
      last,
    );
    return tr;
  }

  function fill(settings, cryptoBotConfigured, testnet, nowPaymentsMissing, nowPaymentsApiUrl) {
    for (const field of settingsForm.querySelectorAll('[name*="."]')) {
      const [group, key] = field.name.split('.');
      const value = settings[group][key];
      if (field.type === 'checkbox') field.checked = !!value;
      else field.value = value ?? '';
    }
    coinPackagesBody.replaceChildren(...settings.packages.filter((p) => p.coins > 0).map(packageRow));
    packagesBody.replaceChildren(...settings.packages.filter((p) => !p.coins).map(packageRow));
    document.querySelector('[data-cryptobot-state]').textContent = cryptoBotConfigured
      ? `API ტოკენი დაყენებულია${testnet ? ' (სატესტო ქსელი, ნამდვილი ფული არ მოდის)' : ''}.`
      : 'API ტოკენი არ არის დაყენებული (Site__CryptoBotToken სერვერზე), ამიტომ კრიპტო საიტზე არ გამოჩნდება.';
    const sandbox = /sandbox/i.test(nowPaymentsApiUrl || '') ? ' (sandbox, ნამდვილი ფული არ მოდის)' : '';
    document.querySelector('[data-nowpayments-state]').textContent = nowPaymentsMissing.length
      ? `სერვერზე არ არის დაყენებული: ${nowPaymentsMissing.join(', ')}, ამიტომ NOWPayments საიტზე არ გამოჩნდება.`
      : `API გასაღები და IPN საიდუმლო დაყენებულია${sandbox}.`;
  }

  async function loadSettings() {
    try {
      const result = await api('/api/admin/settings');
      fill(result.settings, result.cryptoBotConfigured, result.cryptoBotTestnet, result.nowPaymentsMissing || [], result.nowPaymentsApiUrl);
    } catch (error) {
      showMessage(error.message);
    }
  }

  function readSettings() {
    const settings = { bog: {}, cryptoBot: {}, nowPayments: {}, payPal: {}, lavaTop: {}, packages: [] };
    for (const field of settingsForm.querySelectorAll('[name*="."]')) {
      const [group, key] = field.name.split('.');
      settings[group][key] = field.type === 'checkbox' ? field.checked
        : field.type === 'number' ? Number(field.value) : field.value.trim();
    }
    for (const tr of [...coinPackagesBody.children, ...packagesBody.children]) {
      const values = {};
      for (const field of tr.querySelectorAll('input')) {
        values[field.name] = field.type === 'checkbox' ? field.checked : field.type === 'number' ? Number(field.value) : field.value.trim();
      }
      settings.packages.push(values);
    }
    return settings;
  }

  settingsForm.addEventListener('submit', async (event) => {
    event.preventDefault();
    try {
      await api('/api/admin/settings', { method: 'PUT', body: JSON.stringify(readSettings()) });
      showMessage('პარამეტრები შენახულია.', true);
      loadSettings();
    } catch (error) {
      showMessage(error.message);
    }
  });

  // A new package starts as the kind of the button, so that a backpack package doesn't keep the name of a VIP one.
  const newPackages = {
    coins: { id: '', name: '100 Mu Coin', coins: 100, priceGel: 0, priceUsd: 0, priceRub: 0 },
    vip: { id: '', name: 'VIP 30 days', vipDays: 30, legendDays: 0, backpacks: 0 },
    legend: { id: '', name: 'Legend 30 days', vipDays: 0, legendDays: 30, backpacks: 0 },
    pve: { id: '', name: 'PvE buff 7 days', vipDays: 0, legendDays: 0, pveDays: 7, backpacks: 0 },
    backpack: { id: '', name: 'Magic Backpack', vipDays: 0, legendDays: 0, backpacks: 1 },
    vault: { id: 'vault', name: 'Vault expansion', vipDays: 0, legendDays: 0, backpacks: 0, vaultExpansion: true },
    farm: { id: 'farm', name: 'Farm Return', vipDays: 0, legendDays: 0, backpacks: 0, farmReturn: true },
    name: { id: 'name', name: 'Name change', vipDays: 0, legendDays: 0, backpacks: 0, nameChange: true },
    class: { id: 'class', name: 'Class change', vipDays: 0, legendDays: 0, backpacks: 0, classChange: true },
  };
  document.querySelectorAll('[data-add-package]').forEach((button) => button.addEventListener('click', () => {
    const added = newPackages[button.dataset.addPackage];
    (added.coins ? coinPackagesBody : packagesBody).append(packageRow({ priceCoins: 0, ...added, active: true }));
  }));

  // ---------- Mu Coins ----------

  const correction = document.querySelector('[data-correction]');
  const coinSearch = document.querySelector('[data-coin-search]');
  const coinCounts = document.querySelector('[data-coin-counts]');
  const coinAccounts = document.querySelector('[data-coin-accounts]');

  async function loadCoins() {
    try {
      const result = await api(`/api/admin/coins?${new URLSearchParams({ search: coinSearch.value.trim() })}`);
      showAdmin();
      coinCounts.replaceChildren('დაუხარჯავი, ყველა ანგარიშზე ერთად: ', element('b', '', money(result.total, 'MUC')));
      if (!result.accounts.length) {
        const td = element('td', 'empty', 'Mu Coin ჯერ არავის აქვს.');
        td.colSpan = 7;
        const tr = element('tr');
        tr.append(td);
        coinAccounts.replaceChildren(tr);
        return;
      }

      coinAccounts.replaceChildren(...result.accounts.map((a) => {
        const tr = element('tr');
        const change = element('button', 'mini-btn', 'გასწორება');
        change.type = 'button';
        change.addEventListener('click', () => {
          correction.login.value = a.loginName;
          correction.coins.focus();
          correction.scrollIntoView({ block: 'nearest' });
        });
        const buttons = element('td');
        buttons.append(change);
        tr.append(cell(a.loginName), cell(money(a.balance, 'MUC')), cell(money(a.bought, 'MUC')), cell(money(a.spent, 'MUC')), cell(money(a.corrected, 'MUC')), cell(date(a.lastUtc)), buttons);
        return tr;
      }));
    } catch (error) {
      if (!loginForm.hidden) return;
      showMessage(error.message);
    }
  }

  correction.addEventListener('submit', async (event) => {
    event.preventDefault();
    const login = correction.login.value.trim();
    const coins = Number(correction.coins.value);
    const reason = correction.reason.value.trim();
    const effect = coins < 0 ? `ჩამოეჭრება ${money(-coins, 'MUC')}` : `დაერიცხება ${money(coins, 'MUC')}`;
    if (!confirm(`ანგარიშს ${login} ${effect}. გავაგრძელო?`)) return;
    const button = correction.querySelector('button');
    button.disabled = true;
    try {
      const result = await api('/api/admin/coins', { method: 'POST', body: JSON.stringify({ login, coins, reason }) });
      showMessage(`შესრულდა. ${result.login}: ბალანსზეა ${money(result.balance, 'MUC')}.`, true);
      correction.reset();
      loadCoins();
    } catch (error) {
      showMessage(error.message);
    } finally {
      button.disabled = false;
    }
  });

  coinSearch.addEventListener('input', () => {
    clearTimeout(searchTimer);
    searchTimer = setTimeout(loadCoins, 300);
  });
  document.querySelector('[data-coin-reload]').addEventListener('click', loadCoins);

  // ---------- news ----------

  const newsForm = document.querySelector('[data-news]');
  const postsBox = document.querySelector('[data-posts]');
  const openingInput = document.querySelector('[data-opening]');
  const twitchInput = document.querySelector('[data-twitch]');

  // The admin types Tbilisi time (UTC+4, no daylight saving time), whatever the time zone of the browser is.
  const tbilisiOffsetMs = 4 * 60 * 60 * 1000;
  const toTbilisiInput = (utc) => utc ? new Date(new Date(utc).getTime() + tbilisiOffsetMs).toISOString().slice(0, 16) : '';
  const fromTbilisiInput = (value) => value ? new Date(Date.parse(value + ':00Z') - tbilisiOffsetMs).toISOString() : null;

  function postBox(post) {
    const box = element('div', 'admin-box news-edit');
    const field = (label, name, value, multiline) => {
      const input = element(multiline ? 'textarea' : 'input', 'admin-input');
      input.name = name;
      input.value = value ?? '';
      if (multiline) input.rows = 4;
      if (name === 'date') input.type = 'date';
      box.append(element('label', '', label), input);
    };
    field('თარიღი', 'date', (post.dateUtc || new Date().toISOString()).slice(0, 10));
    field('სათაური (EN)', 'titleEn', post.titleEn);
    field('ტექსტი (EN)', 'textEn', post.textEn, true);
    field('სათაური (RU)', 'titleRu', post.titleRu);
    field('ტექსტი (RU)', 'textRu', post.textRu, true);
    field('სათაური (KA)', 'titleKa', post.titleKa);
    field('ტექსტი (KA)', 'textKa', post.textKa, true);
    field('სათაური (ES)', 'titleEs', post.titleEs);
    field('ტექსტი (ES)', 'textEs', post.textEs, true);
    const remove = element('button', 'mini-btn bad', 'პოსტის წაშლა');
    remove.type = 'button';
    remove.addEventListener('click', () => { if (confirm('წავშალო ეს პოსტი?')) box.remove(); });
    box.append(remove);
    return box;
  }

  async function loadNews() {
    try {
      const news = await api('/api/admin/news');
      openingInput.value = toTbilisiInput(news.openingUtc);
      twitchInput.value = news.twitchChannel || '';
      postsBox.replaceChildren(...news.posts.map(postBox));
    } catch (error) {
      showMessage(error.message);
    }
  }

  newsForm.addEventListener('submit', async (event) => {
    event.preventDefault();
    const posts = [...postsBox.querySelectorAll('.news-edit')].map((box) => {
      const get = (name) => box.querySelector(`[name="${name}"]`).value;
      return { dateUtc: `${get('date')}T00:00:00Z`, titleEn: get('titleEn'), textEn: get('textEn'), titleRu: get('titleRu'), textRu: get('textRu'), titleKa: get('titleKa'), textKa: get('textKa'), titleEs: get('titleEs'), textEs: get('textEs') };
    });
    try {
      await api('/api/admin/news', { method: 'PUT', body: JSON.stringify({ openingUtc: fromTbilisiInput(openingInput.value), twitchChannel: twitchInput.value, posts }) });
      showMessage('სიახლეები შენახულია.', true);
      loadNews();
    } catch (error) {
      showMessage(error.message);
    }
  });

  document.querySelector('[data-add-post]').addEventListener('click', () => postsBox.prepend(postBox({})));

  // ---------- Android crash reports ----------

  const crashesBody = document.querySelector('[data-crashes]');
  const crashText = document.querySelector('[data-crash-text]');
  const crashCounts = document.querySelector('[data-crash-counts]');
  const crashKinds = { native: 'ამოვარდა (C++)', java: 'ამოვარდა (Java)', anr: 'გაიყინა (ANR)' };

  async function showCrash(report) {
    try {
      const full = await api(`/api/admin/crash-reports/${encodeURIComponent(report.id)}`);
      crashText.textContent = `${full.device} · Android ${full.android} · ${full.abi}\nავარია: ${date(full.crashedUtc)} · მიღებულია: ${date(full.receivedUtc)}\n\n${full.text}`;
      crashText.hidden = false;
      crashText.scrollIntoView({ behavior: 'smooth', block: 'start' });
    } catch (error) {
      showMessage(error.message);
    }
  }

  async function loadCrashes() {
    try {
      const reports = await api('/api/admin/crash-reports');
      showAdmin();
      const same = {};
      reports.forEach((r) => { same[r.signature] = (same[r.signature] || 0) + 1; });
      crashCounts.replaceChildren('სულ ', element('b', '', reports.length), ' · სხვადასხვა შეცდომა: ', element('b', '', Object.keys(same).length));
      if (!reports.length) {
        const td = element('td', 'empty', 'ავარიები არ არის.');
        td.colSpan = 6;
        crashesBody.replaceChildren(element('tr'));
        crashesBody.firstChild.append(td);
        crashText.hidden = true;
        return;
      }
      crashesBody.replaceChildren(...reports.map((report) => {
        const tr = element('tr');
        const open = element('button', 'mini-btn', 'ნახვა');
        open.type = 'button';
        open.addEventListener('click', () => showCrash(report));
        const remove = element('button', 'mini-btn bad', 'წაშლა');
        remove.type = 'button';
        remove.addEventListener('click', async () => {
          try {
            await api(`/api/admin/crash-reports/${encodeURIComponent(report.id)}`, { method: 'DELETE' });
          } catch (error) {
            showMessage(error.message);
          }
          loadCrashes();
        });
        const buttons = element('td');
        buttons.append(open, ' ', remove);
        tr.append(
          cell(date(report.receivedUtc), report.crashedUtc && `ავარია: ${date(report.crashedUtc)}`),
          cell(report.app),
          cell(report.device, `Android ${report.android}`),
          cell(crashKinds[report.kind] || report.kind),
          cell(report.signature, same[report.signature] > 1 && `ასეთი სულ: ${same[report.signature]}`),
          buttons,
        );
        return tr;
      }));
    } catch (error) {
      if (!loginForm.hidden) return;
      showMessage(error.message);
    }
  }

  document.querySelector('[data-crash-reload]').addEventListener('click', loadCrashes);
  document.querySelector('[data-crash-clear]').addEventListener('click', async () => {
    if (!confirm('წავშალო ყველა ავარიის შეტყობინება?')) return;
    try {
      await api('/api/admin/crash-reports', { method: 'DELETE' });
    } catch (error) {
      showMessage(error.message);
    }
    crashText.hidden = true;
    loadCrashes();
  });

  // ---------- support messenger ----------

  const supportCount = document.querySelector('[data-support-count]');
  const supportChats = document.querySelector('[data-support-chats]');
  const supportChat = document.querySelector('[data-support-chat]');
  const supportMessages = document.querySelector('[data-support-messages]');
  const supportForm = document.querySelector('[data-support-form]');
  let chats = [];
  let chosenChat = null;
  let shownSupport = '';
  let sendingAnswer = false;
  // An answer which isn't sent yet stays with its chat, and so do its photos and videos.
  const answers = new Map();
  const answerFiles = new Map();
  const fileTexts = {
    attach: 'ფოტოს ან ვიდეოს დამატება', remove: 'მოშორება', photo: 'ფოტო', video: 'ვიდეო', download: 'ვიდეოს ჩამოტვირთვა', gone: 'ეს ფოტო აღარ ინახება.',
    wrongFile: 'ფოტო (JPG, PNG, WebP) 10 MB-მდე და ვიდეო (MP4, MOV, WebM) 50 MB-მდე, ერთ ჯერზე მაქსიმუმ 5.',
  };
  const supportPicker = window.OldMuSupportFiles.picker({ form: supportForm, area: supportChat, text: supportForm.text, texts: fileTexts, problem: showMessage });

  const chatName = (chat) => chat.loginName ? `ანგარიში ${chat.loginName}` : chat.name ? `„${chat.name}“ (არ არის შესული)` : 'არ არის შესული';

  function renderSupport() {
    const state = JSON.stringify([chosenChat, chats]);
    if (state === shownSupport) return;
    shownSupport = state;
    const waiting = chats.filter((chat) => chat.waiting).length;
    supportCount.textContent = waiting || '';
    supportCount.hidden = !waiting;
    supportChats.replaceChildren(...chats.map((chat) => {
      const button = element('button', chat.waiting ? 'admin-chat-row waiting' : 'admin-chat-row');
      button.type = 'button';
      button.setAttribute('aria-pressed', String(chat.code === chosenChat));
      const last = chat.messages.at(-1);
      button.append(
        element('b', '', chatName(chat)),
        element('small', '', `${chat.code} · ${chat.language} · ${date(last.sentUtc)}`),
        element('span', '', `${last.fromStaff ? 'შენ: ' : ''}${last.file ? `[${last.file.isVideo ? fileTexts.video : fileTexts.photo}] ` : ''}${last.text}`),
      );
      button.addEventListener('click', () => {
        if (sendingAnswer) return;
        if (chosenChat) answerFiles.set(chosenChat, supportPicker.files);
        chosenChat = chat.code;
        renderSupport();
        supportForm.text.focus();
      });
      return button;
    }));
    if (!chats.length) supportChats.append(element('p', 'hint', 'ჯერ არავის მოუწერია.'));

    const chat = chats.find((c) => c.code === chosenChat);
    supportChat.hidden = !chat;
    if (!chat) return;
    supportChat.querySelector('[data-support-title]').textContent = `${chat.code} · ${chatName(chat)}${chat.loginName && chat.name ? ` · „${chat.name}“` : ''}`;
    supportChat.querySelector('[data-support-close]').hidden = !chat.waiting;
    // Only when there's something new, so that reading further up isn't disturbed.
    const shown = `${chat.code} ${chat.messages.length} ${chat.messages.at(-1).sentUtc}`;
    if (supportMessages.dataset.shown === shown) return;
    if (!supportMessages.dataset.shown?.startsWith(chat.code)) {
      supportForm.text.value = answers.get(chat.code) || '';
      supportPicker.set(answerFiles.get(chat.code) || []);
    }
    supportMessages.dataset.shown = shown;
    supportMessages.replaceChildren(...chat.messages.map((entry) => {
      const node = element('div', entry.fromStaff ? 'support-message' : 'support-message staff');
      if (entry.file) node.append(window.OldMuSupportFiles.view(entry.file, '/api/admin/support/files', fileTexts));
      if (entry.text) node.append(element('p', '', entry.text));
      node.append(element('time', '', date(entry.sentUtc)));
      return node;
    }));
    supportMessages.scrollTop = supportMessages.scrollHeight;
  }

  async function loadSupport() {
    try {
      chats = (await api('/api/admin/support')).chats;
      renderSupport();
    } catch (error) {
      showMessage(error.message);
    }
  }

  async function changeSupport(path, options) {
    try {
      await api(`/api/admin/support/${chosenChat}${path}`, options);
      showMessage('');
      return true;
    } catch (error) {
      showMessage(error.message);
      return false;
    } finally {
      loadSupport();
    }
  }

  supportForm.text.addEventListener('input', () => answers.set(chosenChat, supportForm.text.value));
  supportForm.addEventListener('submit', async (event) => {
    event.preventDefault();
    const text = supportForm.text.value.trim();
    const button = supportForm.querySelector('[type="submit"]');
    if ((!text && !supportPicker.files.length) || sendingAnswer) return;
    // Until it's sent, the page stays with this chat, so that nothing gets to another player.
    sendingAnswer = true;
    button.disabled = true;
    supportForm.text.readOnly = true;
    supportPicker.lock(true);
    const code = chosenChat;
    const sent = () => {
      answers.delete(code);
      supportForm.text.value = '';
    };
    if (supportPicker.files.length) {
      showMessage('');
      const label = button.textContent;
      const answer = await window.OldMuSupportFiles.send(`/api/admin/support/${code}/files`, {
        files: supportPicker.files,
        text,
        progress: (value) => { button.textContent = `იგზავნება… ${value}`; },
        sent: (file) => {
          supportPicker.remove(file);
          sent();
        },
      });
      button.textContent = label;
      if (answer.status === 401) showLogin();
      else if (!answer.ok) showMessage([400, 413].includes(answer.status) ? fileTexts.wrongFile : answer.status === 404 ? 'ეს მიმოწერა აღარ არსებობს.' : 'ფაილი ვერ გაიგზავნა. სცადე ხელახლა.');
      loadSupport();
    } else if (await changeSupport('', { method: 'POST', body: JSON.stringify({ text }) })) {
      sent();
    }
    supportPicker.lock(false);
    supportForm.text.readOnly = false;
    button.disabled = false;
    sendingAnswer = false;
  });
  supportForm.text.addEventListener('keydown', (event) => {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) supportForm.requestSubmit();
  });
  document.querySelector('[data-support-close]').addEventListener('click', () => changeSupport('/close', { method: 'POST' }));
  document.querySelector('[data-support-delete]').addEventListener('click', () => {
    if (confirm(`წავშალო მიმოწერა ${chosenChat}? მოთამაშესაც წაეშლება და უკან ვეღარ დაბრუნდება.`)) changeSupport('', { method: 'DELETE' });
  });

  // ---------- tabs, login ----------

  document.querySelectorAll('[data-tab]').forEach((tab) => tab.addEventListener('click', () => {
    document.querySelectorAll('[data-tab]').forEach((t) => t.setAttribute('aria-selected', String(t === tab)));
    document.querySelectorAll('[data-panel]').forEach((panel) => { panel.hidden = panel.dataset.panel !== tab.dataset.tab; });
    showMessage('');
    if (tab.dataset.tab === 'settings') loadSettings();
    else if (tab.dataset.tab === 'support') loadSupport();
    else if (tab.dataset.tab === 'coins') loadCoins();
    else if (tab.dataset.tab === 'news') loadNews();
    else if (tab.dataset.tab === 'crashes') loadCrashes();
    else loadOrders();
  }));

  statusFilter.addEventListener('change', loadOrders);
  search.addEventListener('input', () => {
    clearTimeout(searchTimer);
    searchTimer = setTimeout(loadOrders, 300);
  });
  document.querySelector('[data-reload]').addEventListener('click', loadOrders);

  loginForm.addEventListener('submit', async (event) => {
    event.preventDefault();
    const loginMessage = loginForm.querySelector('[data-login-message]');
    loginMessage.className = 'form-message';
    try {
      const response = await fetch('/api/admin/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ password: loginForm.password.value }),
      });
      if (!response.ok) {
        const result = await response.json().catch(() => ({}));
        throw new Error(response.status === 401 ? 'პაროლი არასწორია.' : result.error || `შეცდომა ${response.status}`);
      }
      loginForm.password.value = '';
      loadOrders();
      loadSupport();
    } catch (error) {
      loginMessage.textContent = error.message;
      loginMessage.className = 'form-message error';
    }
  });

  logout.addEventListener('click', async () => {
    await fetch('/api/admin/logout', { method: 'POST' }).catch(() => {});
    showLogin();
  });

  loadOrders().then(() => { if (adminBox.hidden) showLogin(); else loadSupport(); });
})();
