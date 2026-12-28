'use strict';

// Draws the emblem of a guild: 8x8 pixels of 16 colors, two pixels per byte, the left one in the high half. 0 is transparent.
window.OldMuGuildEmblem = (() => {
  const colors = ['', '#000000', '#8c8a8d', '#ffffff', '#fe0000', '#ff8a00', '#ffff00', '#8cff01',
    '#00ff00', '#01ff8d', '#00ffff', '#008aff', '#0000fe', '#8c00ff', '#ff00fe', '#ff008c'];

  return (logo) => {
    const canvas = document.createElement('canvas');
    canvas.className = 'guild-emblem';
    canvas.width = 8;
    canvas.height = 8;
    canvas.setAttribute('aria-hidden', 'true');
    const context = canvas.getContext('2d');
    [...atob(logo || '')].slice(0, 32).forEach((char, i) => {
      const pair = char.charCodeAt(0);
      [pair >> 4, pair & 15].forEach((color, side) => {
        if (!color) return;
        context.fillStyle = colors[color];
        context.fillRect((i % 4) * 2 + side, Math.floor(i / 4), 1, 1);
      });
    });
    return canvas;
  };
})();
