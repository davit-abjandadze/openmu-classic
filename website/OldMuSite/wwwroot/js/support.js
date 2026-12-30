'use strict';

// All pages: the support messenger. A button in the corner opens a small window in which visitors write to the staff;
// the answers come into the same window. The chat belongs to a cookie which scripts can't read.
// The photos and videos are in support-files.js.
(() => {
  const { language, georgian, georgianDate, pick } = window.OldMuLocale;
  const texts = pick({
    en: {
      title: 'Support', open: 'Write to support', close: 'Close', send: 'Send', sending: 'Sending…', messages: 'Messages', staff: 'Old MU',
      hello: 'Hello! What can we help you with? The answer comes right here, so look in again later. Never write your password.',
      name: 'Your character (optional)', text: 'Your message', unread: 'New answer',
      tooMany: 'That was a lot at once. Wait a few minutes and try again.', failed: 'The message was not sent. Please try again.',
      attach: 'Add a photo or video', remove: 'Remove', photo: 'Photo', video: 'Video', download: 'Download the video', gone: 'This photo isn’t stored anymore.',
      wrongFile: 'Photos (JPG, PNG, WebP) up to 10 MB and videos (MP4, MOV, WebM) up to 50 MB, 5 at once.',
    },
    ru: {
      title: 'Поддержка', open: 'Написать в поддержку', close: 'Закрыть', send: 'Отправить', sending: 'Отправляем…', messages: 'Сообщения', staff: 'Old MU',
      hello: 'Здравствуйте! Чем помочь? Ответ придёт прямо сюда, поэтому загляните позже ещё раз. Никогда не пишите свой пароль.',
      name: 'Ваш персонаж (необязательно)', text: 'Ваше сообщение', unread: 'Новый ответ',
      tooMany: 'Слишком много сообщений сразу. Подождите несколько минут и попробуйте снова.', failed: 'Сообщение не отправлено. Попробуйте ещё раз.',
      attach: 'Добавить фото или видео', remove: 'Убрать', photo: 'Фото', video: 'Видео', download: 'Скачать видео', gone: 'Это фото больше не хранится.',
      wrongFile: 'Фото (JPG, PNG, WebP) до 10 МБ и видео (MP4, MOV, WebM) до 50 МБ, не больше 5 за раз.',
    },
    ka: {
      title: 'დახმარება', open: 'მოგვწერეთ', close: 'დახურვა', send: 'გაგზავნა', sending: 'იგზავნება…', messages: 'შეტყობინებები', staff: 'Old MU',
      hello: 'გამარჯობა! რაში დაგეხმაროთ? პასუხი აქვე მოვა, ამიტომ მოგვიანებით ისევ შემოიხედეთ. პაროლი არასდროს მოგვწეროთ.',
      name: 'თქვენი პერსონაჟი (სურვილისამებრ)', text: 'თქვენი შეტყობინება', unread: 'ახალი პასუხი',
      tooMany: 'ერთბაშად ბევრი შეტყობინებაა. რამდენიმე წუთში ისევ სცადეთ.', failed: 'შეტყობინება ვერ გაიგზავნა. სცადეთ ხელახლა.',
      attach: 'ფოტოს ან ვიდეოს დამატება', remove: 'მოშორება', photo: 'ფოტო', video: 'ვიდეო', download: 'ვიდეოს ჩამოტვირთვა', gone: 'ეს ფოტო აღარ ინახება.',
      wrongFile: 'ფოტო (JPG, PNG, WebP) 10 MB-მდე და ვიდეო (MP4, MOV, WebM) 50 MB-მდე, ერთ ჯერზე მაქსიმუმ 5.',
    },
    es: {
      title: 'Soporte', open: 'Escribir al soporte', close: 'Cerrar', send: 'Enviar', sending: 'Enviando…', messages: 'Mensajes', staff: 'Old MU',
      hello: '¡Hola! ¿En qué podemos ayudarte? La respuesta llega aquí mismo, así que vuelve a mirar más tarde. Nunca escribas tu contraseña.',
      name: 'Tu personaje (opcional)', text: 'Tu mensaje', unread: 'Nueva respuesta',
      tooMany: 'Demasiados mensajes a la vez. Espera unos minutos e inténtalo de nuevo.', failed: 'El mensaje no se envió. Inténtalo de nuevo.',
      attach: 'Añadir una foto o un vídeo', remove: 'Quitar', photo: 'Foto', video: 'Vídeo', download: 'Descargar el vídeo', gone: 'Esta foto ya no se guarda.',
      wrongFile: 'Fotos (JPG, PNG, WebP) de hasta 10 MB y vídeos (MP4, MOV, WebM) de hasta 50 MB, 5 a la vez.',
    },
  });

  // How many answers the visitor has seen. It's there from the first message on, so the pages of all other visitors
  // don't ask the server for answers.
  const seenKey = 'oldmu-support-seen';
  // The next page goes on like the last one: with the open window and the text which isn't sent yet.
  const openKey = 'oldmu-support-open';
  const draftKey = 'oldmu-support-draft';
  function read(storage, key) {
    try {
      return window[storage].getItem(key);
    } catch {
      return null;
    }
  }

  function write(storage, key, value) {
    try {
      if (value === null) window[storage].removeItem(key);
      else window[storage].setItem(key, value);
    } catch {
      // Without the storage (e.g. blocked by the browser) it lasts as long as the page.
    }
  }

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function button(className, label) {
    const node = element('button', className);
    node.type = 'button';
    node.title = label;
    node.setAttribute('aria-label', label);
    return node;
  }

  const box = element('aside', 'support');
  box.setAttribute('aria-label', texts.title);
  const opener = button('support-open', texts.open);
  const badge = element('span', 'support-badge');
  badge.hidden = true;
  opener.append(element('span', 'support-icon'), badge);

  const close = button('support-close', texts.close);
  const discord = element('span', 'support-discord');
  discord.dataset.discord = ''; // site.js shows it with its link.
  discord.hidden = true;
  const discordLink = element('a', '', 'Discord');
  discordLink.target = '_blank';
  discordLink.rel = 'noopener';
  discordLink.prepend(element('span', 'icon-discord'));
  discord.append(discordLink);
  const head = element('div', 'support-head');
  head.append(element('span', 'support-icon'), element('b', '', texts.title), discord, close);

  const list = element('div', 'support-messages');
  list.setAttribute('role', 'log');
  list.setAttribute('aria-label', texts.messages);
  list.tabIndex = 0;

  const name = element('input', '');
  name.maxLength = 30;
  name.autocomplete = 'off';
  name.placeholder = texts.name;
  name.setAttribute('aria-label', texts.name);
  const text = element('textarea', '');
  text.maxLength = 1000;
  text.rows = 2;
  text.placeholder = texts.text;
  text.setAttribute('aria-label', texts.text);
  text.value = read('sessionStorage', draftKey) || '';
  const problem = element('p', 'support-problem');
  problem.setAttribute('role', 'alert');
  const send = element('button', 'btn btn-red btn-small', texts.send);
  send.type = 'submit';
  const form = element('form', 'support-form');
  form.noValidate = true;
  form.append(name, text, problem, send);

  const view = element('div', 'support-window');
  view.append(head, list, form);
  view.hidden = true;
  box.append(opener, view);
  const picker = window.OldMuSupportFiles.picker({ form, area: view, text, texts, problem: (value) => { problem.textContent = value; } });

  let messages = [];
  let hasChat = read('localStorage', seenKey) !== null;
  let timer = 0;

  const isOpen = () => !view.hidden;
  const answers = () => messages.filter((message) => message.fromStaff).length;

  function time(value) {
    if (georgian) return georgianDate(value, { time: true });
    return new Intl.DateTimeFormat({ en: 'en-US', ru: 'ru-RU', es: 'es-ES' }[language], { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
  }

  function bubble(message) {
    const node = element('div', message.fromStaff ? 'support-message staff' : 'support-message');
    if (message.fromStaff) node.append(element('b', '', texts.staff));
    const content = element('p');
    // Links of the staff can be clicked. What the visitor wrote stays a plain text.
    for (const part of message.fromStaff ? message.text.split(/(https?:\/\/[^\s<>"]+)/) : [message.text]) {
      if (message.fromStaff && /^https?:\/\//.test(part)) {
        const link = element('a', '', part);
        link.href = part;
        link.target = '_blank';
        link.rel = 'noopener';
        content.append(link);
      } else {
        content.append(part);
      }
    }
    if (message.file) node.append(window.OldMuSupportFiles.view(message.file, '/api/support/files', texts));
    if (message.text) node.append(content);
    if (message.sentUtc) node.append(element('time', '', time(message.sentUtc)));
    return node;
  }

  function show(next) {
    const isNew = next.length !== messages.length || next.at(-1)?.sentUtc !== messages.at(-1)?.sentUtc;
    messages = next;
    if (isNew || !list.childElementCount) {
      list.replaceChildren(...[{ fromStaff: true, text: texts.hello }, ...messages].map(bubble));
      list.scrollTop = list.scrollHeight;
    }

    // Who is signed in is known to the server, and later messages belong to the same chat.
    name.hidden = messages.length > 0 || document.cookie.split('; ').includes('oldmu_signed_in=1');
    if (isOpen() && hasChat) write('localStorage', seenKey, String(answers()));
    const unread = hasChat ? Math.max(0, answers() - Number(read('localStorage', seenKey))) : 0;
    badge.hidden = !unread;
    badge.textContent = unread || '';
    opener.title = unread ? texts.unread : texts.open;
    opener.setAttribute('aria-label', opener.title);
  }

  async function load() {
    clearTimeout(timer);
    if (!document.hidden) {
      try {
        const response = await fetch('/api/support', { cache: 'no-store' });
        if (response.ok) show((await response.json()).messages);
      } catch {
        // The next try comes by itself.
      }
    }
    plan();
  }

  function plan() {
    clearTimeout(timer);
    if (hasChat) timer = setTimeout(load, isOpen() ? 5000 : 30000);
  }

  function open(focus) {
    view.hidden = false;
    box.classList.add('open');
    write('sessionStorage', openKey, '1');
    show(messages);
    list.scrollTop = list.scrollHeight;
    if (focus) text.focus();
    if (hasChat) load();
  }

  opener.addEventListener('click', () => open(true));
  close.addEventListener('click', () => {
    view.hidden = true;
    box.classList.remove('open');
    write('sessionStorage', openKey, null);
    opener.focus();
    plan();
  });
  view.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') close.click();
  });

  text.addEventListener('input', () => {
    write('sessionStorage', draftKey, text.value || null);
    problem.textContent = '';
  });
  // Enter sends; on a touch keyboard it stays a new line, there's no Shift for it.
  text.addEventListener('keydown', (event) => {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing && !matchMedia('(pointer: coarse)').matches) {
      event.preventDefault();
      form.requestSubmit();
    }
  });

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    if (send.disabled || (!text.value.trim() && !picker.files.length)) {
      text.focus();
      return;
    }

    send.disabled = true;
    send.textContent = texts.sending;
    text.readOnly = true;
    picker.lock(true);
    problem.textContent = '';
    const fields = { name: name.hidden ? null : name.value, page: location.pathname, language };
    const sent = (result) => {
      hasChat = true;
      text.value = '';
      write('sessionStorage', draftKey, null);
      show(result.messages);
    };
    try {
      let response;
      if (picker.files.length) {
        response = await window.OldMuSupportFiles.send('/api/support/files', {
          files: picker.files,
          text: text.value.trim(),
          fields,
          progress: (value) => { send.textContent = `${texts.sending} ${value}`; },
          sent: (file, result) => {
            picker.remove(file);
            sent(result);
          },
        });
      } else {
        response = await fetch('/api/support', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ text: text.value, ...fields }),
        });
        if (response.ok) sent(await response.json());
      }

      if (!response.ok) {
        problem.textContent = response.status === 429 ? texts.tooMany : response.status === 400 || response.status === 413 ? texts.wrongFile : texts.failed;
      }
    } catch {
      problem.textContent = texts.failed;
    }

    send.disabled = false;
    send.textContent = texts.send;
    text.readOnly = false;
    picker.lock(false);
    text.focus();
    plan();
  });

  // Links like "write to us" on the pages open the window.
  document.addEventListener('click', (event) => {
    if (!event.target.closest('a[href="#support"]')) return;
    event.preventDefault();
    open(true);
  });
  document.addEventListener('visibilitychange', () => { if (!document.hidden && hasChat) load(); });

  document.body.append(box);
  show([]);
  if (read('sessionStorage', openKey) || location.hash === '#support') open(false);
  else if (hasChat) load();
})();
