(() => {
  'use strict';
  const card = document.querySelector('[data-next-event-card]');
  if (!card) return;
  const day = 24 * 3600;
  const entrance = 5 * 60; // The entrance of an event is open for 5 minutes.
  const pad = (n) => String(n).padStart(2, '0');

  // The times come from the schedule further down the page, so there is only one place to change them.
  const starts = [];
  document.querySelectorAll('#events [data-times]').forEach((cell) => {
    const name = cell.parentElement.firstElementChild.textContent;
    cell.dataset.times.split(',').forEach((time) => {
      const [h, m] = time.split(':').map(Number);
      starts.push({ name, time, at: (h * 60 + m) * 60 });
    });
  });
  if (!starts.length) return;

  const name = card.querySelector('[data-event-name]');
  const start = card.querySelector('[data-event-start]');
  const left = card.querySelector('[data-event-left]');

  function tick() {
    // Seconds since midnight in Tbilisi (UTC+4, no summer time), whatever the visitor's own time zone is.
    const now = (Math.floor(Date.now() / 1000) + 4 * 3600) % day;
    // An event stays here while its entrance is open: its wait is between -entrance and 0 then.
    const wait = (event) => (event.at - now + entrance - 1 + day) % day - entrance + 1;
    const next = starts.reduce((best, event) => (wait(event) < wait(best) ? event : best));
    const seconds = wait(next);
    const open = seconds <= 0;
    card.classList.toggle('open', open);
    name.textContent = next.name;
    start.textContent = next.time;
    left.textContent = open
      ? card.dataset.now
      : [Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60].map(pad).join(':');
  }

  tick();
  card.hidden = false;
  setInterval(tick, 1000);
})();
