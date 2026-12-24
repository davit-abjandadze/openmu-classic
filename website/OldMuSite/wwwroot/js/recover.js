'use strict';

// The page to which the letters lead (/recover): asks for a letter, sets a new password (#password=...) and
// confirms an e-mail address (#email=...). The token is behind the #, so it's never sent with the request of a page.
(() => {
  const { language, t } = window.OldMuLocale;
  const views = [...document.querySelectorAll('[data-view]')];

  const rules = {
    account: (v) => /^[A-Za-z0-9]{4,10}$/.test(v.trim()) || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v.trim()) ? null : 'Enter your login or your e-mail address.',
    password: (v) => /^[\x21-\x7E]{6,20}$/.test(v) ? null : 'The password must have 6 to 20 characters (latin letters, digits, symbols), without spaces.',
    repeat: (v, form) => v === form.password.value ? null : "The passwords don't match.",
  };

  const readLink = () => /^#(password|email)=([\w-]+)$/.exec(location.hash) || [];

  function markField(form, name, error) {
    const field = form.querySelector(`[data-field="${name}"]`);
    if (!field) return;
    const hint = field.querySelector('.hint');
    field.classList.toggle('invalid', !!error);
    hint.textContent = error ? t(error) : hint.dataset.hint;
  }

  function showError(form, text) {
    const message = form.querySelector('[data-message]');
    message.textContent = text;
    message.className = text ? 'form-message error' : 'form-message';
  }

  function showView() {
    const name = readLink()[1] || 'request';
    views.forEach((view) => {
      const form = view.querySelector('form');
      view.hidden = view.dataset.view !== name;
      view.querySelector('[data-success]').classList.remove('show');
      form.hidden = false;
      showError(form, '');
    });
  }

  function setUp(id, path, createBody) {
    const form = document.getElementById(id);
    const submit = form.querySelector('[data-submit]');
    const label = submit.textContent;
    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      showError(form, '');
      let first = null;
      form.querySelectorAll('[data-field]').forEach(({ dataset: { field } }) => {
        const error = rules[field](form[field].value, form);
        markField(form, field, error);
        if (error && !first) first = field;
      });
      if (first) {
        form[first].focus();
        return;
      }

      submit.disabled = true;
      submit.textContent = t('Please wait…');
      try {
        const response = await fetch(`/api/account/${path}`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(createBody(form)),
        });
        const result = await response.json().catch(() => ({}));
        if (response.ok) {
          const success = form.parentElement.querySelector('[data-success]');
          const login = success.querySelector('[data-login]');
          if (login) login.textContent = result.login;
          form.reset();
          form.hidden = true;
          success.classList.add('show');

          // The link is used, so it doesn't have to stay in the address bar and the history.
          if (location.hash) history.replaceState(null, '', location.pathname);
          return;
        }

        showError(form, t(result.error || 'Something went wrong. Please try again.'));
        if (result.field) {
          markField(form, result.field, result.error);
          form[result.field]?.focus();
        }
      } catch {
        showError(form, t('The server could not be reached. Please try again.'));
      } finally {
        submit.disabled = false;
        submit.textContent = label;
      }
    });
  }

  setUp('request-form', 'recovery', (form) => ({ account: form.account.value.trim(), language }));
  setUp('password-form', 'recovery/password', (form) => ({ token: readLink()[2], password: form.password.value, passwordRepeat: form.repeat.value }));
  setUp('email-form', 'email/confirm', () => ({ token: readLink()[2] }));

  document.querySelectorAll('[data-restart]').forEach((link) => link.addEventListener('click', (event) => {
    event.preventDefault();
    history.replaceState(null, '', location.pathname);
    showView();
  }));
  window.addEventListener('hashchange', showView);
  showView();
})();
