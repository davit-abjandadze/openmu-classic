'use strict';

// Photos and videos in the support chats, for the window of the visitors (support.js) and the admin page (admin.js):
// picking them, sending them and showing them. The server checks everything again.
window.OldMuSupportFiles = (() => {
  // Phones make jpg of their own photo formats when only these are accepted.
  const accepted = ['image/jpeg', 'image/png', 'image/webp', 'video/mp4', 'video/quicktime', 'video/webm'];
  const isVideo = (file) => file.type.startsWith('video/');
  const isFine = (file) => accepted.includes(file.type) && file.size > 0 && file.size <= (isVideo(file) ? 50_000_000 : 10_000_000);
  const maximumFiles = 5;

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

  function preview(file) {
    if (isVideo(file)) return element('span', 'support-video-icon');
    const canvas = element('canvas');
    canvas.width = canvas.height = 80;
    createImageBitmap(file).then((image) => {
      const side = Math.min(image.width, image.height);
      canvas.getContext('2d').drawImage(image, (image.width - side) / 2, (image.height - side) / 2, side, side, 0, 0, 80, 80);
      image.close();
    }).catch(() => {});
    return canvas;
  }

  // Adds the button for photos and videos to a form, next to its send button. They can also be pasted into the text
  // or dropped onto the area.
  function picker({ form, area, text, texts, problem }) {
    let files = [];
    let locked = false;
    const send = form.querySelector('[type="submit"]');
    const input = element('input');
    input.type = 'file';
    input.multiple = true;
    input.accept = accepted.join(',');
    input.hidden = true;
    const attach = button('support-attach', texts.attach);
    const picked = element('div', 'support-picked');
    picked.hidden = true;
    const row = element('div', 'support-send');
    send.before(picked, row);
    row.append(attach, input, send);

    function set(next) {
      files = next;
      picked.hidden = !files.length;
      picked.replaceChildren(...files.map((file) => {
        const chip = element('span', 'support-chip');
        const remove = button('support-close', `${texts.remove}: ${file.name}`);
        remove.addEventListener('click', () => {
          if (locked) return;
          set(files.filter((other) => other !== file));
          text.focus();
        });
        chip.append(preview(file), element('span', '', file.name), remove);
        return chip;
      }));
    }

    function add(list) {
      if (locked || !list.length) return;
      const fine = list.filter(isFine);
      problem(fine.length < list.length || files.length + fine.length > maximumFiles ? texts.wrongFile : '');
      set([...files, ...fine].slice(0, maximumFiles));
    }

    attach.addEventListener('click', () => { if (!locked) input.click(); });
    input.addEventListener('change', () => {
      add([...input.files]);
      input.value = '';
      text.focus();
    });
    text.addEventListener('paste', (event) => {
      // Text from an office program comes with a picture of it; the text is meant.
      if (!event.clipboardData.files.length || event.clipboardData.types.includes('text/plain')) return;
      event.preventDefault();
      add([...event.clipboardData.files]);
    });
    const hasFiles = (event) => event.dataTransfer?.types.includes('Files');
    area.addEventListener('dragover', (event) => { if (hasFiles(event)) event.preventDefault(); });
    area.addEventListener('drop', (event) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      add([...event.dataTransfer.files]);
    });

    return {
      get files() { return files; },
      set,
      remove: (file) => set(files.filter((other) => other !== file)),
      lock(value) {
        locked = value;
        attach.disabled = value;
      },
    };
  }

  // fetch doesn't tell how much is sent already, and a video takes a while.
  function upload(address, body, progress) {
    return new Promise((resolve) => {
      const request = new XMLHttpRequest();
      request.open('POST', address);
      request.responseType = 'json';
      request.upload.addEventListener('progress', (event) => { if (event.lengthComputable) progress(event.loaded / event.total); });
      request.addEventListener('loadend', () => resolve({ ok: request.status === 200, status: request.status, result: request.response || {} }));
      request.send(body);
    });
  }

  // Sends the files one after the other, the text together with the first one. "sent" is called after each of them, so that
  // the form can forget it: a second try after a problem sends only the rest. Returns the answer to the last request.
  async function send(address, { files, text, fields = {}, progress, sent }) {
    let answer;
    for (const [index, file] of files.entries()) {
      const body = new FormData();
      Object.entries(fields).forEach(([name, value]) => { if (value) body.append(name, value); });
      if (!index && text) body.append('text', text);
      body.append('file', file);
      answer = await upload(address, body, (part) => progress(`${files.length > 1 ? `${index + 1}/${files.length} · ` : ''}${Math.floor(part * 100)}%`));
      if (!answer.ok) break;
      sent(file, answer.result);
    }
    return answer;
  }

  // A photo or video in a message. The heights are fixed (support.css), so that the messages don't jump while it loads.
  function view(file, address, texts) {
    const url = `${address}/${file.id}`;
    const link = element('a', 'support-file');
    link.href = url;
    link.target = '_blank';
    link.rel = 'noopener';
    if (!file.isVideo) {
      const image = element('img');
      image.alt = texts.photo;
      image.loading = 'lazy';
      image.addEventListener('error', () => link.replaceWith(element('p', 'support-gone', texts.gone)));
      image.src = url;
      link.append(image);
      return link;
    }

    const video = element('video', 'support-file');
    video.controls = true;
    video.playsInline = true;
    video.preload = 'metadata';
    video.setAttribute('aria-label', texts.video);
    // Not every browser plays the videos of every phone; then it can still be saved.
    video.addEventListener('error', () => {
      link.className = '';
      link.textContent = texts.download;
      link.download = '';
      const other = element('p');
      other.append(link);
      video.replaceWith(other);
    });
    video.src = url;
    return video;
  }

  return { picker, send, view };
})();
