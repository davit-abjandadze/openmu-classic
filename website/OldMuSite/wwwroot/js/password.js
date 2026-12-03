'use strict';

// The password change form: login, current password and the new one twice.
(() => {
  const { t } = window.OldMuLocale;
  const form = document.getElementById('password-form');
  const message = form.querySelector('[data-message]');
  const submit = form.querySelector('[data-submit]');
  const success = document.querySelector('[data-success]');

  const rules = {
    login: (v) => /^[A-Za-z0-9]{4,10}$/.test(v.trim()) ? null : 'The login must have 4 to 10 letters (a–z) or digits.',
    current: (v) => v ? null : 'Enter your current password.',
    password: (v) => {
      if (!/^[\x21-\x7E]{6,20}$/.test(v)) return 'The password must have 6 to 20 characters (latin letters, digits, symbols), without spaces.';
      if (v.toLowerCase() === form.login.value.trim().toLowerCase()) return 'The password must not be the same as the login.';
      if (v === form.current.value) return 'The new password must be different from the current one.';
      return null;
    },
    repeat: (v) => v === form.password.value ? null : "The passwords don't match.",
  };

  function showError(text) {
    message.textContent = text;
    message.className = 'form-message error';
  }

  function clearError() {
    message.textContent = '';
    message.className = 'form-message';
  }

  function markField(name, error) {
    const field = form.querySelector(`[data-field="${name}"]`);
    if (!field) return;
    const hint = field.querySelector('.hint');
    field.classList.toggle('invalid', !!error);
    hint.textContent = error ? t(error) : hint.dataset.hint;
  }

  function validate() {
    let first = null;
    for (const [name, rule] of Object.entries(rules)) {
      const error = rule(form[name].value);
      markField(name, error);
      if (error && !first) first = name;
    }
    return first;
  }

  // Validate a field when leaving it, and again while typing once it was marked invalid.
  for (const name of Object.keys(rules)) {
    const input = form[name];
    input.addEventListener('blur', () => { if (input.value) markField(name, rules[name](input.value)); });
    input.addEventListener('input', () => {
      if (input.closest('.field').classList.contains('invalid')) markField(name, rules[name](input.value));
    });
  }

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    clearError();
    const invalid = validate();
    if (invalid) {
      form[invalid].focus();
      return;
    }

    submit.disabled = true;
    submit.textContent = t('Please wait…');
    try {
      const response = await fetch('/api/account/password', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          login: form.login.value.trim(),
          currentPassword: form.current.value,
          newPassword: form.password.value,
          newPasswordRepeat: form.repeat.value,
        }),
      });
      const result = await response.json().catch(() => ({}));
      if (response.ok) {
        form.hidden = true;
        success.querySelector('[data-success-login]').textContent = result.login;
        success.classList.add('show');
        return;
      }

      const text = t(result.error || 'Something went wrong. Please try again.');
      showError(text);
      if (result.field) {
        markField(result.field, result.error);
        form[result.field]?.focus();
      }
    } catch {
      showError(t('The server could not be reached. Please try again.'));
    } finally {
      submit.disabled = false;
      submit.textContent = t('Change password');
    }
  });
})();
