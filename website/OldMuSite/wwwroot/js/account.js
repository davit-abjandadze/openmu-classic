'use strict';

// The account page: sign in with the login and password of the game, then see the characters, the statuses,
// the Discord link and the donations. The session is a cookie which scripts can't read; nothing is kept here.
(() => {
  const { language, georgian, georgianDate, page, pick, number, t } = window.OldMuLocale;
  const locale = { en: 'en-US', ru: 'ru-RU', ka: 'ka-GE' }[language];
  const views = ['loading', 'unavailable', 'signin', 'account'].map((name) => [name, document.querySelector(`[data-${name}]`)]);
  const account = document.querySelector('[data-account]');
  const signIn = document.getElementById('signin-form');
  const discord = document.getElementById('discord-form');
  const email = document.getElementById('email-form');
  const find = (name) => account.querySelector(`[data-${name}]`);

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

  function money(amount, currency) {
    const digits = { minimumFractionDigits: Number.isInteger(amount) ? 0 : 2, maximumFractionDigits: 2 };
    return currency === 'GEL'
      ? `${new Intl.NumberFormat(locale, digits).format(amount)}\u00a0₾`
      : new Intl.NumberFormat(locale, { style: 'currency', currency, currencyDisplay: 'narrowSymbol', ...digits }).format(amount);
  }

  function packageName(order) {
    const days = (count) => pick({
      en: `${count} ${count === 1 ? 'day' : 'days'}`,
      ru: `${count} ${{ one: 'день', few: 'дня', many: 'дней', other: 'дня' }[new Intl.PluralRules('ru-RU').select(count)]}`,
      ka: `${count} დღე`,
    });
    if (order.newName) return `${t('Name change')}: ${order.newName}`;
    const parts = [];
    if (order.vipDays) parts.push(`VIP ${days(order.vipDays)}`);
    if (order.legendDays) parts.push(`Legend ${days(order.legendDays)}`);
    if (order.backpacks) parts.push(t('Magic Backpack') + (order.backpacks > 1 ? ` ×${order.backpacks}` : ''));
    return parts.join(' + ');
  }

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

  function showNotice(text, good = false) {
    find('notice').textContent = text;
    find('notice').classList.toggle('ok', good);
    find('notice').hidden = !text;
  }

  function render({ account: data, orders }) {
    // The donation page sent the player here to sign in for a name change.
    if (new URLSearchParams(location.search).get('for') === 'name') {
      markSignedIn(true);
      location.replace(`${page('/donate')}#name`);
      return;
    }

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

    hideCode();
    find('discord-linked').hidden = !data.discord;
    find('discord-unlinked').hidden = !!data.discord;
    find('discord-user').textContent = data.discord
      ? t('Linked to {name}').replace('{name}', () => data.discord.userName || data.discord.characterName || 'Discord')
      : '';

    fill(find('characters'), data.characters.map((character) => [
      cell(character.name),
      cell(t(character.characterClass || '')),
      cell(number(character.level), 'num'),
      cell(number(character.resets), 'num'),
      cell(townButton(character.name), 'num'),
    ]), 'There are no characters on this account yet.');

    fill(find('orders'), orders.map((order) => {
      const link = document.createElement('a');
      link.href = `${page('/donate')}?order=${encodeURIComponent(order.id)}`;
      link.textContent = order.code;
      return [
        cell(date(order.createdUtc)),
        cell(link),
        cell(order.character),
        cell(packageName(order)),
        cell(money(order.amount, order.currency), 'num'),
        cell(t(statusTexts[order.status] || 'Being checked'), order.status === 'delivered' ? 'delivered' : ''),
      ];
    }), 'There are no donations of this account.');
    markSignedIn(true);
    show('account');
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

  // Logs the account out of the game, e.g. when it's still in the game on another computer.
  find('kick').addEventListener('click', () => {
    showNotice('');
    find('kick-confirm').hidden = false;
    find('kick-yes').focus();
  });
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

  const copy = find('copy');
  copy.textContent = t('Copy');
  copy.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(find('code').textContent);
      copy.textContent = t('Copied!');
      setTimeout(() => { copy.textContent = t('Copy'); }, 1800);
    } catch {
      // Without the clipboard the code can still be typed.
    }
  });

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
