'use strict';

// The Global Market page: everybody sees the items on sale. Players who are signed in on the account page sell and buy
// with the character which is in the game at that moment; the game server moves the items.
(() => {
  const { page, pick } = window.OldMuLocale;
  const $ = (name) => document.querySelector(`[data-market-${name}]`);
  const dialog = $('dialog');

  const text = pick({
    en: {
      groups: ['All', 'Weapons', 'Shields', 'Armor', 'Wings', 'Other'],
      sorts: ['Newest', 'Level ↓', 'Price ↑', 'Price ↓'],
      mine: 'My sales', options: 'Options', filters: 'Filters', done: 'Show', details: 'Item details', durability: 'Durability', pieces: 'Pieces',
      payment: 'Payment', buy: 'Buy', cancel: 'Take off sale', collect: 'Collect payment', sell: 'Sell an item', close: 'Close', more: 'Show more',
      you: 'You', sold: (buyer) => `Sold to ${buyer}`,
      loading: 'Loading…', empty: 'No items found', noSales: 'You have nothing on sale.', nothing: 'There is nothing to sell in the inventory of this character.',
      closed: 'The market is closed right now. The items on it are safe.',
      unavailable: 'The market is not available right now. Please try again later.',
      signIn: 'Sign in', signInText: 'Sign in with the login and password of the game to buy and sell.',
      enter: 'Enter the game with your character, then try again here.', again: 'Try again',
      pick: 'Choose an item and set a price in one or more currencies. The item waits on the market, also when you are offline. The payment comes into your inventory while you are in the game.',
      character: (name) => `Items of ${name}`,
      limit: (hours) => `What is not sold within ${hours} hours comes back into your inventory.`,
      left: (hours, minutes) => `On sale for ${hours} h ${minutes} min more`, expired: 'Not sold in time. It comes back into your inventory when you are in the game.',
      sellPieces: (count) => `How many of ${count}`, together: 'The price is for all of them together.',
      done_sell: 'Your item is on sale.', done_buy: 'Done! The item is in your inventory.', done_cancel: 'The item is back in your inventory.', done_collect: 'The payment is in your inventory.',
      problems: {
        busy: 'Close the trade, warehouse or shop window in the game first, or finish the Olympiad match.',
        itemNotAvailable: 'This item has changed or is not in your inventory anymore.',
        invalidPrice: 'This price is not possible.',
        tooManyListings: 'You have no free place on the market. Take something off sale or collect a payment first.',
        listingNotAvailable: 'This item is not on sale anymore.',
        ownListing: 'This is your own item.',
        lackOfCurrency: 'You do not have enough for this price in your inventory.',
        exactAmountNeeded: 'Bundles are not split. Put the exact number of jewels into your inventory.',
        inventoryFull: 'There is not enough space in your inventory. What did not fit waits here.',
        failed: 'It did not work and nothing changed. Please try again.',
        slow: 'Too many requests. Wait a minute and try again.',
        unknown: 'The server did not answer. Look into your inventory before you try again.',
      },
    },
    ru: {
      groups: ['Все', 'Оружие', 'Щиты', 'Броня', 'Крылья', 'Прочее'],
      sorts: ['Новые', 'Уровень ↓', 'Цена ↑', 'Цена ↓'],
      mine: 'Мои продажи', options: 'Опции', filters: 'Фильтры', done: 'Показать', details: 'Детали предмета', durability: 'Прочность', pieces: 'Штук',
      payment: 'Оплата', buy: 'Купить', cancel: 'Снять с продажи', collect: 'Забрать оплату', sell: 'Продать предмет', close: 'Закрыть', more: 'Показать ещё',
      you: 'Вы', sold: (buyer) => `Продано: ${buyer}`,
      loading: 'Загрузка…', empty: 'Предметы не найдены', noSales: 'Вы ничего не продаёте.', nothing: 'В инвентаре этого персонажа нечего продать.',
      closed: 'Рынок сейчас закрыт. Предметы на нём в безопасности.',
      unavailable: 'Рынок сейчас недоступен. Попробуйте позже.',
      signIn: 'Войти', signInText: 'Чтобы покупать и продавать, войдите с логином и паролем от игры.',
      enter: 'Зайдите в игру своим персонажем и попробуйте здесь ещё раз.', again: 'Попробовать ещё раз',
      pick: 'Выберите предмет и укажите цену в одной или нескольких валютах. Предмет ждёт на рынке, даже когда вы не в игре. Оплата приходит в инвентарь, пока вы в игре.',
      character: (name) => `Предметы персонажа ${name}`,
      limit: (hours) => `Что не продано за ${hours} ч., возвращается в инвентарь.`,
      left: (hours, minutes) => `Продаётся ещё ${hours} ч. ${minutes} мин.`, expired: 'Не продано вовремя. Предмет вернётся в инвентарь, когда вы будете в игре.',
      sellPieces: (count) => `Сколько из ${count}`, together: 'Цена указана за всё вместе.',
      done_sell: 'Предмет выставлен на продажу.', done_buy: 'Готово! Предмет в вашем инвентаре.', done_cancel: 'Предмет снова в вашем инвентаре.', done_collect: 'Оплата в вашем инвентаре.',
      problems: {
        busy: 'Сначала закройте в игре окно обмена, склада или магазина или закончите матч Олимпиады.',
        itemNotAvailable: 'Предмет изменился или его больше нет в инвентаре.',
        invalidPrice: 'Такая цена невозможна.',
        tooManyListings: 'На рынке нет свободного места. Снимите что-нибудь с продажи или заберите оплату.',
        listingNotAvailable: 'Этот предмет больше не продаётся.',
        ownListing: 'Это ваш собственный предмет.',
        lackOfCurrency: 'В инвентаре не хватает для этой цены.',
        exactAmountNeeded: 'Связки не делятся. Положите в инвентарь точное количество камней.',
        inventoryFull: 'В инвентаре не хватает места. То, что не поместилось, ждёт здесь.',
        failed: 'Не получилось, ничего не изменилось. Попробуйте ещё раз.',
        slow: 'Слишком много запросов. Подождите минуту и попробуйте ещё раз.',
        unknown: 'Сервер не ответил. Проверьте инвентарь, прежде чем пробовать снова.',
      },
    },
    ka: {
      groups: ['ყველა', 'იარაღი', 'ფარები', 'ჯავშანი', 'ფრთები', 'სხვა'],
      sorts: ['უახლესი', 'დონე ↓', 'ფასი ↑', 'ფასი ↓'],
      mine: 'ჩემი გაყიდვები', options: 'ოფციები', filters: 'ფილტრები', done: 'ჩვენება', details: 'ნივთის დეტალები', durability: 'გამძლეობა', pieces: 'ცალი',
      payment: 'გადახდა', buy: 'ყიდვა', cancel: 'გაყიდვიდან მოხსნა', collect: 'თანხის აღება', sell: 'ნივთის გაყიდვა', close: 'დახურვა', more: 'მეტის ჩვენება',
      you: 'თქვენ', sold: (buyer) => `გაიყიდა: ${buyer}`,
      loading: 'იტვირთება…', empty: 'ნივთები ვერ მოიძებნა', noSales: 'გასაყიდად არაფერი გაქვთ გამოტანილი.', nothing: 'ამ პერსონაჟის ინვენტარში გასაყიდი არაფერია.',
      closed: 'მარკეტი ახლა დახურულია. იქ დადებულ ნივთებს არაფერი მოუვა.',
      unavailable: 'მარკეტი ახლა მიუწვდომელია. სცადეთ მოგვიანებით.',
      signIn: 'შესვლა', signInText: 'ყიდვისა და გაყიდვისთვის შედით თამაშის ლოგინითა და პაროლით.',
      enter: 'შედით თამაშში თქვენი პერსონაჟით და სცადეთ აქ ხელახლა.', again: 'ხელახლა ცდა',
      pick: 'აირჩიეთ ნივთი და მიუთითეთ ფასი ერთ ან რამდენიმე ვალუტაში. ნივთი მარკეტზე იყიდება მაშინაც, როცა თამაშში არ ხართ. საფასური ინვენტარში მოგივათ, როცა თამაშში იქნებით.',
      character: (name) => `${name}-ის ნივთები`,
      limit: (hours) => `რაც ${hours} საათში არ გაიყიდება, ინვენტარში დაგიბრუნდებათ.`,
      left: (hours, minutes) => `იყიდება კიდევ ${hours} სთ ${minutes} წთ`, expired: 'ვადაში არ გაიყიდა. ინვენტარში დაგიბრუნდებათ, როცა თამაშში იქნებით.',
      sellPieces: (count) => `რამდენი ცალი (სულ ${count})`, together: 'ფასი ყველა ცალზეა ერთად.',
      done_sell: 'ნივთი გასაყიდად გამოტანილია.', done_buy: 'მზადაა! ნივთი თქვენს ინვენტარშია.', done_cancel: 'ნივთი ისევ თქვენს ინვენტარშია.', done_collect: 'საფასური თქვენს ინვენტარშია.',
      problems: {
        busy: 'ჯერ დახურეთ თამაშში გაცვლის, საწყობის ან მაღაზიის ფანჯარა, ან დაასრულეთ ოლიმპიადის მატჩი.',
        itemNotAvailable: 'ეს ნივთი შეიცვალა ან ინვენტარში აღარ არის.',
        invalidPrice: 'ასეთი ფასი არ შეიძლება.',
        tooManyListings: 'მარკეტზე ადგილი აღარ გაქვთ. ჯერ რამე მოხსენით გაყიდვიდან ან აიღეთ საფასური.',
        listingNotAvailable: 'ეს ნივთი აღარ იყიდება.',
        ownListing: 'ეს თქვენი ნივთია.',
        lackOfCurrency: 'ინვენტარში ამ ფასისთვის საკმარისი არ გაქვთ.',
        exactAmountNeeded: 'შეკრული ჯოულები არ იშლება. ინვენტარში ზუსტი რაოდენობა ჩადეთ.',
        inventoryFull: 'ინვენტარში ადგილი არ გყოფნით. რაც ვერ ჩაეტია, აქ გელოდებათ.',
        failed: 'არ გამოვიდა და არაფერი შეცვლილა. სცადეთ ხელახლა.',
        slow: 'ძალიან ბევრი მოთხოვნაა. ერთი წუთი დაიცადეთ და სცადეთ ხელახლა.',
        unknown: 'სერვერმა არ უპასუხა. სანამ კიდევ სცდით, შეამოწმეთ ინვენტარი.',
      },
    },
    es: {
      groups: ['Todo', 'Armas', 'Escudos', 'Armadura', 'Alas', 'Otros'],
      sorts: ['Más nuevos', 'Nivel ↓', 'Precio ↑', 'Precio ↓'],
      mine: 'Mis ventas', options: 'Opciones', filters: 'Filtros', done: 'Mostrar', details: 'Detalles del ítem', durability: 'Durabilidad', pieces: 'Unidades',
      payment: 'Pago', buy: 'Comprar', cancel: 'Retirar de la venta', collect: 'Cobrar', sell: 'Vender un ítem', close: 'Cerrar', more: 'Mostrar más',
      you: 'Tú', sold: (buyer) => `Vendido a ${buyer}`,
      loading: 'Cargando…', empty: 'No se encontraron ítems', noSales: 'No tienes nada en venta.', nothing: 'En el inventario de este personaje no hay nada que vender.',
      closed: 'El mercado está cerrado en este momento. Los ítems que hay en él están a salvo.',
      unavailable: 'El mercado no está disponible en este momento. Inténtalo más tarde.',
      signIn: 'Entrar', signInText: 'Entra con el usuario y la contraseña del juego para comprar y vender.',
      enter: 'Entra al juego con tu personaje e inténtalo aquí de nuevo.', again: 'Intentar de nuevo',
      pick: 'Elige un ítem y pon un precio en una o varias monedas. El ítem espera en el mercado, también cuando no estás conectado. El pago llega a tu inventario mientras estás en el juego.',
      character: (name) => `Ítems de ${name}`,
      limit: (hours) => `Lo que no se vende en ${hours} horas vuelve a tu inventario.`,
      left: (hours, minutes) => `En venta ${hours} h ${minutes} min más`, expired: 'No se vendió a tiempo. Volverá a tu inventario cuando estés en el juego.',
      sellPieces: (count) => `Cuántas de ${count}`, together: 'El precio es por todas juntas.',
      done_sell: 'Tu ítem está en venta.', done_buy: '¡Listo! El ítem está en tu inventario.', done_cancel: 'El ítem está otra vez en tu inventario.', done_collect: 'El pago está en tu inventario.',
      problems: {
        busy: 'Cierra primero en el juego la ventana de comercio, almacén o tienda, o termina el combate de la Olimpiada.',
        itemNotAvailable: 'Este ítem ha cambiado o ya no está en tu inventario.',
        invalidPrice: 'Este precio no es posible.',
        tooManyListings: 'No te queda sitio en el mercado. Retira algo de la venta o cobra antes un pago.',
        listingNotAvailable: 'Este ítem ya no está en venta.',
        ownListing: 'Este ítem es tuyo.',
        lackOfCurrency: 'No tienes suficiente en tu inventario para este precio.',
        exactAmountNeeded: 'Los paquetes de joyas no se dividen. Pon en tu inventario el número exacto de joyas.',
        inventoryFull: 'No hay espacio suficiente en tu inventario. Lo que no cupo espera aquí.',
        failed: 'No funcionó y no cambió nada. Inténtalo de nuevo.',
        slow: 'Demasiadas solicitudes. Espera un minuto e inténtalo de nuevo.',
        unknown: 'El servidor no respondió. Mira tu inventario antes de intentarlo de nuevo.',
      },
    },
  });
  // The names of the items and options are the ones of the game, which are English in every language.
  const currencyNames = {
    '14-13-0': 'Bless', '14-14-0': 'Soul', '14-16-0': 'Life', '12-15-0': 'Chaos', '14-11-5': 'Silver Medal',
    '14-11-8': 'Kundun +1', '14-11-9': 'Kundun +2', '14-11-10': 'Kundun +3', '14-11-11': 'Kundun +4', '14-11-12': 'Kundun +5',
  };
  const currencies = Object.keys(currencyNames);
  const optionNames = {
    zen: 'Zen after kill', defenseRate: 'Defense rate', reflect: 'Reflect damage', damageDecrease: 'Damage decrease',
    maximumMana: 'Max mana', maximumHealth: 'Max HP', manaAfterKill: 'Mana after kill', healthAfterKill: 'HP after kill',
    attackSpeed: 'Attack speed', damage: 'Damage', wizardryDamage: 'Wizardry damage', excellentDamage: 'Excellent damage chance',
    defense: 'Defense', healthRecovery: 'HP recovery', ignoreDefense: 'Ignore defense', maximumAbility: 'Max AG', damageReceived: 'Damage received',
  };
  // 'DL' belongs at the end of this list once the Dark Lord is open for players.
  const classes = ['DW', 'DK', 'Elf', 'MG'];
  const checks = ['skill', 'luck', 'excellent'];
  // The options which can be chosen in the filter, by the group of items (the index in text.groups) which has them.
  // A percentage of life or mana is an excellent option, except for the small one of a ring; wings have a plain number.
  const percent = (value) => (value.endsWith('%') ? Number.parseFloat(value) : 0);
  const isOption = (...keys) => ({ key }) => keys.includes(key);
  const isExcellentShare = (name) => ({ key, value }) => key === name && percent(value) >= 4;
  const isPlainAmount = (name) => ({ key, value }) => key === name && !value.endsWith('%');
  const isDamage = ({ key }) => key === 'damage' || key === 'wizardryDamage';
  const optionFilters = [
    [1, 'Excellent damage chance', isOption('excellentDamage')],
    [1, 'Damage +Level/20', (option) => isDamage(option) && option.value.startsWith('+Level')],
    [1, 'Damage +2%', (option) => isDamage(option) && percent(option.value) > 0],
    [1, 'Attack speed', isOption('attackSpeed')],
    [1, 'HP after kill', isOption('healthAfterKill')],
    [1, 'Mana after kill', isOption('manaAfterKill')],
    [3, 'Max HP', isExcellentShare('maximumHealth')],
    [3, 'Max mana', isExcellentShare('maximumMana')],
    [3, 'Damage decrease', isOption('damageDecrease')],
    [3, 'Reflect damage', isOption('reflect')],
    [3, 'Defense rate', ({ key, value }) => key === 'defenseRate' && percent(value) > 0],
    [3, 'Zen after kill', isOption('zen')],
    [4, 'Max HP', isPlainAmount('maximumHealth')],
    [4, 'Max mana', isPlainAmount('maximumMana')],
    [4, 'Ignore defense', isOption('ignoreDefense')],
  ].map(([group, name, matches]) => ({ group, name, matches, input: Object.assign(document.createElement('input'), { type: 'checkbox' }) }));
  // What one level of the usual option adds: +4 of damage and defense are +5 of a shield's defense rate and +1% of the others.
  const optionSteps = { damage: 4, wizardryDamage: 4, defense: 4, defenseRate: 5 };
  const shareOptions = ['healthRecovery', 'maximumMana', 'maximumAbility'];
  const optionLevels = 4;
  const rowsPerStep = 100;
  const refreshSeconds = 30;

  let state = 'loading';
  let settings = { maximumListings: 0, maximumAmount: 0 };
  let onSale = [];
  let own = null;
  let trader = null;
  let lastAnswer = '';
  let characterClass = 0;
  let category = 0;
  let onlyMine = false;
  let limit = rowsPerStep;
  let selectedId = null;

  function categoryOf({ group, number }) {
    if (group < 6) return 1;
    if (group === 6) return 2;
    if (group < 12) return 3;
    return group === 12 && number < 7 ? 4 : 5;
  }

  const titleOf = ({ name }, pieces) => name + (pieces > 1 ? ` × ${pieces}` : '');

  // What the page shows of an item, from the description of the game server.
  function toThing(item) {
    const wearable = item.durability != null;
    return {
      ...item,
      title: titleOf(item, item.pieces),
      level: wearable ? item.level : 0,
      picture: pictureName(item),
      classes: item.classes.map((number) => classes[number]).filter(Boolean),
      category: categoryOf(item),
      optionLevel: optionLevelOf(item),
      tags: [
        ...checks.filter((name) => item[name]).map((name) => name[0].toUpperCase() + name.slice(1)).reverse(),
        ...item.options.map(({ key, value }) => `${optionNames[key] ?? key} ${value}`),
      ],
    };
  }
  function optionLevelOf({ options }) {
    return Math.max(0, ...options.map(({ key, value }) => {
      if (value.endsWith('%')) return shareOptions.includes(key) && (key === 'healthRecovery' || percent(value) < 4) ? percent(value) : 0;
      return Number(value) / optionSteps[key] || 0;
    }));
  }
  const toListing = (listing) => ({ ...listing, item: toThing(listing.item) });

  function element(tag, className, ...content) {
    const el = document.createElement(tag);
    if (className) el.className = className;
    el.append(...content);
    return el;
  }

  function button(className, onClick, ...content) {
    const el = element('button', className, ...content);
    el.type = 'button';
    el.addEventListener('click', onClick);
    return el;
  }

  // Pictures are named by group and number. These items look different at each level, as in the game
  // (FindInventoryModel of the client); a level which isn't listed has no picture.
  const picturesByLevel = {
    '13-14': { 0: '13-14' },
    '14-11': { 0: '14-11', 3: '14-11-3', 5: '14-11-5', 6: '14-11-5', 8: '14-11-8', 9: '14-11-8', 10: '14-11-8', 11: '14-11-8', 12: '14-11-8' },
    '14-23': { 0: '14-23' },
    '14-24': { 0: '14-24' },
  };
  // A bundle shows its jewel.
  const bundledJewels = { '12-30': '14-13', '12-31': '14-14', '12-136': '14-16', '12-137': '14-22', '12-141': '12-15' };
  const pictureName = ({ group, number, level }) => {
    const key = `${group}-${number}`;
    return picturesByLevel[key] ? picturesByLevel[key][level] : bundledJewels[key] ?? key;
  };

  // The list is drawn often, so a picture which doesn't exist is only asked for once.
  const missingPictures = new Set();
  function picture({ picture: name }) {
    const src = `/img/items/${name}.webp?v=1`;
    const sign = () => element('i', '', '◇');
    if (!name || missingPictures.has(src)) return sign();
    const img = document.createElement('img');
    img.loading = 'lazy';
    img.src = src;
    img.alt = '';
    img.addEventListener('error', () => { missingPictures.add(src); img.replaceWith(sign()); });
    return img;
  }

  function price(amounts) {
    const tags = currencies.map((key, index) => amounts?.[key]
      ? element('b', index > 4 ? 'market-kundun' : `market-currency-${index}`, `${amounts[key]} × ${currencyNames[key]}`)
      : null);
    return element('span', 'market-price', ...tags.filter(Boolean));
  }

  function describe(thing, ...more) {
    const lines = [element('small', '', thing.classes.join(' · ') || text.groups[thing.category])];
    if (thing.tags.length) {
      // No line break within one option.
      const options = element('small', 'market-options', thing.tags.map((name) => name.replaceAll(' ', '\u00a0')).join(' · '));
      options.title = thing.tags.join(' · ');
      lines.push(options);
    }
    return element('span', 'market-name', thing.title, ...lines, ...more);
  }

  // How long an own item is still on sale. Everybody's list doesn't have it.
  function timeOf({ id, sold }) {
    const end = !sold && own?.find((listing) => listing.id === id)?.expiresUtc;
    if (!end) return null;
    const minutes = Math.ceil((new Date(end) - Date.now()) / 60000);
    return minutes > 0 ? text.left(Math.floor(minutes / 60), minutes % 60) : text.expired;
  }

  const sellerOf = (listing) => (listing.sold ? text.sold(listing.buyer) : listing.mine ? text.you : listing.seller);

  // The chosen entry stays chosen when the list changes.
  function setOptions(select, names) {
    const index = Math.max(0, select.selectedIndex);
    select.replaceChildren(...names.map((name, value) => new Option(name, value)));
    select.selectedIndex = Math.min(index, names.length - 1);
  }

  function renderFilters(found, shown) {
    $('classes').replaceChildren(...[text.groups[0], ...classes].map((name, index) => {
      const el = button('', () => { characterClass = index; render(); $('classes').children[index].focus(); }, name);
      el.setAttribute('aria-pressed', String(index === characterClass));
      return el;
    }));
    $('categories').replaceChildren(...text.groups.map((name, index) => {
      const count = found.filter((listing) => !index || listing.item.category === index).length;
      const el = button('', () => { category = index; render(); $('categories').children[index].focus(); }, name, element('span', '', String(count)));
      el.setAttribute('aria-pressed', String(index === category));
      return el;
    }));
    const used = [characterClass, category, $('level').selectedIndex, $('currency').selectedIndex, $('option').selectedIndex,
      ...checks.map((name) => $(name).checked), ...optionFilters.map(({ input }) => input.checked)].filter(Boolean).length;
    $('open-filters').textContent = text.filters + (used ? ` · ${used}` : '');
    $('open-filters').classList.toggle('active', used > 0);
    $('done').textContent = `${text.done} · ${shown}`;
  }

  function actionOf(listing) {
    if (listing.sold) return 'collect';
    return listing.mine ? 'cancel' : 'buy';
  }

  function renderDetails(listing) {
    const panel = $('details');
    const close = button('market-close', closePanel, '×');
    close.setAttribute('aria-label', text.close);
    panel.replaceChildren(close, element('h2', 'market-label', text.details));
    if (!listing) return;
    const thing = listing.item;
    const action = actionOf(listing);
    const facts = [
      thing.durability != null && `${text.durability} · ${thing.durability}`,
      thing.pieces > 1 && `${text.pieces} · ${thing.pieces}`,
      timeOf(listing),
    ];
    panel.append(
      element('div', 'market-art', picture(thing)),
      element('h3', '', thing.title),
      element('p', '', thing.classes.join(' · ')),
      element('div', 'market-options', ...thing.tags.map((name) => element('div', '', name))),
      ...facts.filter(Boolean).map((fact) => element('p', '', fact)),
      element('p', '', sellerOf(listing)),
      element('h2', 'market-label', text.payment),
      element('div', 'market-foot', price(listing.price), button('btn btn-red', () => openDialog(action, listing), text[action])),
    );
  }

  function emptyText() {
    if (onlyMine && !isSignedIn()) return [text.signInText, ' ', Object.assign(element('a', '', text.signIn), { href: page('/account') })];
    if (state === 'loading' || (onlyMine && !own)) return [text.loading];
    return [onlyMine && !own.length ? text.noSales : text.empty];
  }

  function render() {
    const currency = currencies[$('currency').selectedIndex - 1];
    const sorts = currency ? 4 : 2; // a price order needs one currency
    if ($('sort').length !== sorts) setOptions($('sort'), text.sorts.slice(0, sorts));
    const query = $('search').value.trim().toLowerCase();
    const listings = onlyMine ? own ?? [] : onSale;
    const found = listings.filter(({ item: thing, price: amounts, seller }) =>
      (!characterClass || thing.classes.includes(classes[characterClass - 1]))
      && (!currency || amounts?.[currency])
      && thing.level >= $('level').selectedIndex
      && thing.optionLevel >= $('option').selectedIndex
      && checks.every((name) => !$(name).checked || thing[name])
      && optionFilters.every(({ input, matches }) => !input.checked || thing.options.some(matches))
      && `${thing.title} ${seller}`.toLowerCase().includes(query));
    const shown = found.filter((listing) => !category || listing.item.category === category);
    const order = $('sort').selectedIndex;
    if (order === 1) shown.sort((a, b) => b.item.level - a.item.level);
    if (order > 1) shown.sort((a, b) => (a.price[currency] - b.price[currency]) * (order === 2 ? 1 : -1));
    const selected = shown.find((listing) => listing.id === selectedId) ?? shown[0];
    selectedId = selected?.id;

    $('note').textContent = text[state] && state !== 'loading' ? text[state] : '';
    $('sell').disabled = state !== 'open';
    $('all').setAttribute('aria-pressed', String(!onlyMine));
    $('mine').setAttribute('aria-pressed', String(onlyMine));
    $('mine').textContent = text.mine + (own && settings.maximumListings ? ` · ${own.length}/${settings.maximumListings}` : '');
    renderFilters(found, shown.length);
    const isRowFocused = $('rows').contains(document.activeElement);
    $('rows').replaceChildren(...shown.slice(0, limit).map((listing) => {
      const row = button('market-row', () => {
        selectedId = listing.id;
        render();
        $('rows').querySelector('[aria-current]').focus({ preventScroll: true });
        if (narrow.matches) openPanel($('details'));
      }, element('span', 'market-item', picture(listing.item), describe(listing.item)), price(listing.price), element('span', listing.sold ? 'market-sold' : '', sellerOf(listing)));
      if (listing === selected) row.setAttribute('aria-current', 'true');
      return row;
    }));
    if (!shown.length) $('rows').append(element('p', 'market-empty', ...emptyText()));
    if (shown.length > limit) $('rows').append(button('market-more', () => { limit += rowsPerStep; render(); }, text.more));
    if (isRowFocused) $('rows').querySelector('[aria-current]')?.focus({ preventScroll: true });
    renderDetails(selected);
  }

  function changeFilter() {
    limit = rowsPerStep;
    render();
  }

  function reset() {
    characterClass = category = 0;
    $('search').value = '';
    checks.forEach((name) => { $(name).checked = false; });
    optionFilters.forEach(({ input }) => { input.checked = false; });
    ['level', 'currency', 'option', 'sort'].forEach((name) => { $(name).selectedIndex = 0; });
    changeFilter();
  }

  // The session cookie can't be read here; account.js leaves this mark beside it.
  const isSignedIn = () => document.cookie.split('; ').includes('oldmu_signed_in=1');

  async function loadMarket() {
    try {
      const response = await fetch('/api/market', { cache: 'no-cache' });
      if (!response.ok) throw new Error(String(response.status));
      const answer = await response.text();
      if (answer !== lastAnswer) {
        const market = JSON.parse(answer);
        state = market.settings ? 'open' : 'closed';
        settings = market.settings ?? settings;
        onSale = market.settings ? market.listings.map(toListing) : [];
        amounts.forEach(({ input }) => { input.max = settings.maximumAmount; });
        lastAnswer = answer;
      }
    } catch {
      [state, lastAnswer] = ['unavailable', ''];
    }
    markOwn();
  }

  async function loadOwn() {
    if (!isSignedIn()) {
      [own, trader] = [null, null];
      return;
    }
    try {
      const response = await fetch('/api/market/me', { cache: 'no-store' });
      if (response.status === 401) forgetSession();
      if (!response.ok) throw new Error(String(response.status));
      const answer = await response.json();
      own = answer.listings.map((listing) => ({ ...toListing(listing), mine: true }));
      trader = answer.trader && { ...answer.trader, items: answer.trader.items.map((entry) => ({ ...entry, item: toThing(entry.item) })) };
    } catch {
      trader = null;
      if (!isSignedIn()) own = null;
    }
    markOwn();
  }

  function forgetSession() {
    document.cookie = 'oldmu_signed_in=; path=/; max-age=0; samesite=strict';
  }

  function markOwn() {
    const ids = new Set(own?.map((listing) => listing.id));
    onSale.forEach((listing) => { listing.mine = ids.has(listing.id); });
  }

  async function refresh(withOwn) {
    const before = lastAnswer;
    await Promise.all([loadMarket(), withOwn && loadOwn()]);
    // An own item which isn't on sale anymore was sold in the meantime.
    const ids = new Set(onSale.map((listing) => listing.id));
    const isSold = !withOwn && state === 'open' && own?.some((listing) => !listing.sold && !ids.has(listing.id));
    if (isSold) await loadOwn();
    if (withOwn || isSold || !lastAnswer || lastAnswer !== before) render();
  }

  // On small screens the filters and, on a narrow one, the details slide in over the list.
  const narrow = matchMedia('(max-width: 700px)');
  const compact = matchMedia('(max-width: 1000px), (max-height: 500px)');
  let panel = null;
  let opener = null;
  function openPanel(el) {
    opener = el === $('details') ? $('rows').querySelector('[aria-current]') : $('open-filters');
    panel = el;
    panel.classList.add('open');
    $('shade').hidden = false;
    $('open-filters').setAttribute('aria-expanded', String(el === $('filters')));
    panel.focus({ preventScroll: true });
  }
  function closePanel() {
    if (!panel) return;
    panel.classList.remove('open');
    panel = null;
    $('shade').hidden = true;
    $('open-filters').setAttribute('aria-expanded', 'false');
    opener?.focus({ preventScroll: true });
  }
  [narrow, compact].forEach((query) => query.addEventListener('change', closePanel));
  document.addEventListener('keydown', (event) => { if (event.key === 'Escape' && !dialog.open) closePanel(); });

  // The window for everything which needs the player: selling, buying, taking off sale and collecting a payment.
  const amounts = currencies.map((key) => {
    const input = Object.assign(document.createElement('input'), { type: 'number', min: 0, step: 1, placeholder: '0', inputMode: 'numeric' });
    $('amounts').append(element('label', '', currencyNames[key], input));
    return { key, input };
  });
  // Of a stack also only a part can be sold.
  const pieces = Object.assign(document.createElement('input'), { type: 'number', min: 1, step: 1, required: true, inputMode: 'numeric' });
  const piecesLabel = element('span', '');
  const piecesField = element('label', 'market-pieces', piecesLabel, pieces, element('small', '', text.together));
  $('amounts').before(piecesField);
  let submit = null;

  const chosenItem = () => trader?.items.find((entry) => entry.id === $('inventory').querySelector(':checked')?.value);
  const chosenPrice = () => Object.fromEntries(amounts.map(({ key, input }) => [key, Number(input.value)]).filter(([, amount]) => amount > 0));

  function updatePieces() {
    const count = chosenItem()?.item.pieces ?? 1;
    piecesField.hidden = pieces.disabled = count < 2;
    piecesLabel.textContent = text.sellPieces(count);
    pieces.max = pieces.value = count;
  }

  function updateTotal() {
    const entry = chosenItem();
    const total = chosenPrice();
    const count = pieces.disabled ? 1 : pieces.valueAsNumber;
    $('total').replaceChildren(...(entry ? [element('b', '', titleOf(entry.item, count))] : []), price(total));
    $('submit').disabled = !entry || !Object.keys(total).length || !pieces.checkValidity();
  }

  function fillDialog(title, submitText, content, onSubmit) {
    $('dialog-title').textContent = title;
    $('submit').textContent = submitText;
    $('submit').disabled = false;
    $('dialog-text').replaceChildren(...content);
    $('editor').hidden = true;
    amounts.forEach(({ input }) => { input.value = ''; input.disabled = true; });
    pieces.disabled = true;
    $('inventory').replaceChildren();
    $('total').replaceChildren();
    $('error').textContent = '';
    submit = onSubmit;
  }

  async function openDialog(action, listing) {
    closePanel();
    const again = () => openDialog(action, listing);
    if (!dialog.open) {
      fillDialog(text[action], text[action], [text.loading], null);
      $('submit').disabled = true;
      dialog.showModal();
    }
    // The items may have changed in the game since the page was opened.
    await loadOwn();
    if (!dialog.open) return;
    if (!isSignedIn()) {
      fillDialog(text[action], text.signIn, [text.signInText], () => { location.href = page('/account'); });
      return;
    }
    if (!own) {
      fillDialog(text[action], text.again, [text.unavailable], again);
      return;
    }
    if (!trader) {
      fillDialog(text[action], text.again, [text.enter], again);
      return;
    }
    if (listing) {
      const content = element('span', 'market-item', picture(listing.item), describe(listing.item, element('small', '', sellerOf(listing))));
      fillDialog(text[action], text[action], [content], () => send(action, action === 'buy' ? 'buy' : 'take', { id: listing.id }));
      $('total').replaceChildren(price(listing.price));
      return;
    }
    if (!trader.items.length) {
      fillDialog(text.sell, text.again, [text.nothing], again);
      return;
    }
    fillDialog(text.sell, text.sell, [
      element('b', '', text.character(trader.character)),
      element('div', '', text.pick, settings.listingHours ? ` ${text.limit(settings.listingHours)}` : ''),
    ], () => {
      const { id, version } = chosenItem();
      return send(action, 'sell', { itemId: id, version, price: chosenPrice(), pieces: pieces.disabled ? null : pieces.valueAsNumber });
    });
    $('editor').hidden = false;
    amounts.forEach(({ input }) => { input.disabled = false; });
    // Equal items are one entry, and the equipment comes before the jewels.
    const versions = trader.items.map((entry) => entry.version);
    const entries = trader.items.filter((entry, index) => versions.indexOf(entry.version) === index)
      .sort((a, b) => a.item.category - b.item.category || b.item.level - a.item.level || a.item.title.localeCompare(b.item.title));
    $('inventory').replaceChildren(...entries.map(({ id, version, item }, index) => {
      const input = Object.assign(document.createElement('input'), { type: 'radio', name: 'item', value: id, checked: index === 0 });
      const count = versions.filter((other) => other === version).length;
      const facts = [item.durability != null && `${text.durability} · ${item.durability}`, count > 1 && `× ${count}`]
        .filter(Boolean).map((fact) => element('small', '', fact));
      return element('label', 'market-slot', input, picture(item), describe(item, ...facts));
    }));
    updatePieces();
    updateTotal();
  }

  async function send(action, path, body) {
    let status = 'unknown';
    const sender = submit;
    try {
      const response = await fetch(`/api/market/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
      const answer = await response.json().catch(() => ({}));
      if (response.ok) status = answer.status;
      else if (response.status === 401) forgetSession();
      else if (response.status === 429) status = 'slow';
      else if (response.status === 400) status = 'failed';
    } catch {
      // The status stays unknown.
    }
    // The player may have closed the window or opened another one in the meantime.
    const isStillOpen = dialog.open && submit === sender;
    if (isStillOpen && (!isSignedIn() || status === 'notInGame')) {
      await openDialog(action, action === 'sell' ? undefined : [...onSale, ...own ?? []].find((listing) => listing.id === body.id));
      return;
    }
    if (status === 'closed') state = 'closed';
    const message = status === 'success' ? text[`done_${action}`] : text.problems[status] ?? text[status] ?? text.problems.failed;
    if (status === 'success' && isStillOpen) dialog.close();
    if (status === 'success' || !isStillOpen) {
      showNotice(message);
    } else {
      $('error').textContent = message;
      // Another try doesn't help when the item is gone.
      $('submit').disabled = ['listingNotAvailable', 'itemNotAvailable', 'ownListing', 'closed'].includes(status);
    }
    await refresh(true);
  }

  let noticeTimer;
  function showNotice(message) {
    $('notice').textContent = message;
    clearTimeout(noticeTimer);
    noticeTimer = setTimeout(() => { $('notice').textContent = ''; }, 6000);
  }

  $('form').addEventListener('input', () => {
    $('error').textContent = '';
    if (!$('editor').hidden) updateTotal();
  });
  $('inventory').addEventListener('change', () => { updatePieces(); updateTotal(); });
  $('form').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (!submit || $('submit').disabled) return;
    $('submit').disabled = true;
    $('error').textContent = '';
    await submit();
  });
  $('dialog-close').addEventListener('click', () => dialog.close());
  $('sell').addEventListener('click', () => openDialog('sell'));
  $('all').addEventListener('click', () => { onlyMine = false; reset(); });
  $('mine').addEventListener('click', () => { onlyMine = true; reset(); });
  $('clear').addEventListener('click', reset);
  $('open-filters').addEventListener('click', () => openPanel($('filters')));
  $('done').addEventListener('click', closePanel);
  $('shade').addEventListener('click', closePanel);
  ['search', 'sort', 'currency', 'level', 'option', 'options', ...checks].forEach((name) => $(name).addEventListener('input', changeFilter));

  const isWatched = () => document.visibilityState === 'visible' && !dialog.open;
  document.addEventListener('visibilitychange', () => { if (isWatched()) refresh(true); });
  setInterval(() => { if (isWatched()) refresh(false); }, refreshSeconds * 1000);

  setOptions($('level'), Array.from({ length: 16 }, (_, level) => `+${level}`));
  setOptions($('option'), Array.from({ length: optionLevels + 1 }, (_, level) => `+${level * optionSteps.damage}`));
  $('options').append(...[1, 3, 4].map((group) => element('details', '',
    element('summary', 'market-label', `${text.options}: ${text.groups[group]}`),
    ...optionFilters.filter((option) => option.group === group).map(({ name, input }) => element('label', '', input, name)))));
  setOptions($('currency'), [text.groups[0], ...currencies.map((key) => currencyNames[key])]);
  render();
  refresh(true);
})();
