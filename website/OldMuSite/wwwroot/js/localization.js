'use strict';

window.OldMuLocale = (() => {
  const russian = document.documentElement.lang === 'ru';
  const locale = russian ? 'ru-RU' : 'en-US';
  const numbers = new Intl.NumberFormat(locale);
  const plurals = new Intl.PluralRules(locale);
  const translations = {
    'Checking…': 'Проверяем…',
    'Offline': 'Не в сети',
    'Online now': 'В сети',
    'server offline': 'сервер не в сети',
    'Coming soon': 'Скоро',
    'Status unknown': 'Статус неизвестен',
    'Loading…': 'Загрузка…',
    'Open ranking': 'Открыть рейтинг',
    'Nobody is ranked here yet.': 'В рейтинге пока никого нет.',
    'No character found.': 'Персонаж не найден.',
    'The ranking is not available right now.': 'Рейтинг сейчас недоступен.',
    'All': 'Все',
    'Character': 'Персонаж',
    'Class': 'Класс',
    'Level': 'Уровень',
    'Resets': 'Ресеты',
    'Prestige': 'Престиж',
    'Kills': 'Убийства',
    'Deaths': 'Смерти',
    'Score': 'Очки',
    'Games': 'Игры',
    'The best characters by resets, then level.': 'Лучшие персонажи по числу ресетов, затем по уровню.',
    'PvP prestige of this week – kill players on the PvP spots and win duels. Resets every week.':
      'Престиж PvP за неделю. Сражайтесь в PvP-зонах и побеждайте в дуэлях. Рейтинг обнуляется каждую неделю.',
    'PvP prestige of all time.': 'Престиж PvP за всё время.',
    'The sum of all Devil Square scores of a character.': 'Сумма очков персонажа на Площади Дьявола.',
    'The sum of all Blood Castle scores of a character.': 'Сумма очков персонажа в Кровавом замке.',
    'Dark Wizard': 'Тёмный маг',
    'Soul Master': 'Повелитель душ',
    'Grand Master': 'Великий маг',
    'Dark Knight': 'Тёмный рыцарь',
    'Blade Knight': 'Рыцарь клинка',
    'Blade Master': 'Мастер клинка',
    'Fairy Elf': 'Эльфийка',
    'Muse Elf': 'Эльфийка-муза',
    'High Elf': 'Высшая эльфийка',
    'Magic Gladiator': 'Магический гладиатор',
    'Duel Master': 'Мастер дуэлей',
    'Sword': 'Меч',
    'Axe': 'Топор',
    'Mace': 'Булава',
    'Spear': 'Копьё',
    'Bow': 'Лук',
    'Staff': 'Посох',
    'Shield': 'Щит',
    'Helm': 'Шлем',
    'Armor': 'Броня',
    'Weapons': 'Оружие',
    'Swords': 'Мечи',
    'Axes': 'Топоры',
    'Maces': 'Булавы',
    'Spears': 'Копья',
    'Bows': 'Луки',
    'Staffs': 'Посохи',
    'Shields': 'Щиты',
    'Helms': 'Шлемы',
    'Armors': 'Броня',
    'Pants': 'Штаны',
    'Gloves': 'Перчатки',
    'Boots': 'Сапоги',
    'Strength': 'Сила',
    'Agility': 'Ловкость',
    'Vitality': 'Выносливость',
    'Energy': 'Энергия',
    'Leadership': 'Лидерство',
    'Item': 'Предмет',
    'No item for this choice.': 'По этим фильтрам предметов нет.',
    'Requires (excellent +0)': 'Требования (Excellent +0)',
    'Copy the command': 'Скопировать команду',
    'Low items': 'Простые предметы',
    'Middle items': 'Средние предметы',
    'High items': 'Высокие предметы',
    'Tier': 'Уровень',
    'drop level': 'уровень выпадения',
    'Give in': 'Сдать',
    'Copied!': 'Скопировано!',
    'The item exchange is switched off at the moment.': 'Обмен предметов сейчас отключён.',
    'The list is not available right now.': 'Список сейчас недоступен.',
    'The login must have 4 to 10 letters (a–z) or digits.': 'Логин должен содержать от 4 до 10 латинских букв (a–z) или цифр.',
    'The login must have 4 to 10 letters (a-z) or digits.': 'Логин должен содержать от 4 до 10 латинских букв (a–z) или цифр.',
    'The password must have 6 to 20 characters (latin letters, digits, symbols), without spaces.':
      'Пароль должен содержать от 6 до 20 символов: латинские буквы, цифры или знаки, без пробелов.',
    'The password must have 6 to 20 characters, without spaces.': 'Пароль должен содержать от 6 до 20 символов без пробелов.',
    'The password must not be the same as the login.': 'Пароль не должен совпадать с логином.',
    "The passwords don't match.": 'Пароли не совпадают.',
    'Accept the terms to create an account.': 'Чтобы создать аккаунт, примите условия.',
    'Preparing the security check…': 'Готовим проверку безопасности…',
    'The security check could not be loaded.': 'Не удалось загрузить проверку безопасности.',
    'Your browser could not run the security check.': 'Браузер не смог выполнить проверку безопасности.',
    'Security check passed': 'Проверка безопасности пройдена',
    'Please wait…': 'Подождите…',
    'Something went wrong. Please try again.': 'Произошла ошибка. Попробуйте ещё раз.',
    'The server could not be reached. Please try again.': 'Не удалось связаться с сервером. Попробуйте ещё раз.',
    'Create account': 'Создать аккаунт',
    'Too many requests. Wait a few minutes and try again.': 'Слишком много запросов. Подождите несколько минут и попробуйте снова.',
    'The security check is missing. Reload the page and try again.': 'Проверка безопасности отсутствует. Обновите страницу и попробуйте снова.',
    'The security check is invalid. Reload the page and try again.': 'Проверка безопасности недействительна. Обновите страницу и попробуйте снова.',
    'That was too fast. Wait a moment and try again.': 'Запрос отправлен слишком быстро. Немного подождите и попробуйте снова.',
    'The security check has expired. Try again.': 'Срок проверки безопасности истёк. Попробуйте ещё раз.',
    'The security check failed. Try again.': 'Проверка безопасности не пройдена. Попробуйте ещё раз.',
    'The security check was already used. Try again.': 'Эта проверка безопасности уже использована. Попробуйте ещё раз.',
    'Too many accounts were created in the last hour. Please try again later.': 'За последний час создано слишком много аккаунтов. Попробуйте позже.',
    'This login is already taken.': 'Этот логин уже занят.',
    'The server refused this login or password.': 'Сервер отклонил этот логин или пароль.',
    'Registration is not available right now. Please try again later.': 'Регистрация сейчас недоступна. Попробуйте позже.',
    'Enter your current password.': 'Введите текущий пароль.',
    'The new password must be different from the current one.': 'Новый пароль должен отличаться от текущего.',
    'The login or the current password is wrong.': 'Неверный логин или текущий пароль.',
    'The account is in the game. Log out first, then try again.': 'Аккаунт сейчас в игре. Сначала выйдите из игры, затем попробуйте снова.',
    "The password of this account can't be changed here.": 'Пароль этого аккаунта здесь сменить нельзя.',
    'The password change is not available right now. Please try again later.': 'Смена пароля сейчас недоступна. Попробуйте позже.',
    'Change password': 'Сменить пароль',
    'Crypto (Telegram)': 'Криптовалюта (Telegram)',
    'USDT, TON, BTC and more through @CryptoBot. Confirmed automatically.': 'USDT, TON, BTC и другие через @CryptoBot. Подтверждается автоматически.',
    'Crypto (any wallet)': 'Криптовалюта (любой кошелёк)',
    'USDC, USDT, BTC, ETH, LTC and more from any wallet or exchange (Coinbase, Binance, Kraken, MetaMask, …). Confirmed automatically.':
      'USDC, USDT, BTC, ETH, LTC и другие с любого кошелька или биржи (Coinbase, Binance, Kraken, MetaMask, …). Подтверждается автоматически.',
    'Pay with crypto': 'Оплатить криптовалютой',
    'Less than the price has arrived. Send the rest to the same address on the payment page, or contact us with the order code.':
      'Поступило меньше нужной суммы. Отправьте остаток на тот же адрес со страницы оплаты или свяжитесь с нами, указав код заказа.',
    'Your payment was seen. Waiting for the confirmations of the network, which can take a while. This page updates by itself.':
      'Ваш платёж замечен. Ждём подтверждений сети, это может занять некоторое время. Страница обновится сама.',
    'Georgian bank transfer': 'Перевод в грузинский банк',
    'In GEL, from a Georgian bank (Bank of Georgia, TBC, …).': 'В лари, из грузинского банка (Bank of Georgia, TBC, …).',
    'paid in crypto at the current rate': 'оплата криптовалютой по текущему курсу',
    'Donations are not open yet. Please come back later.': 'Пожертвования пока не принимаются. Загляните позже.',
    'Copy': 'Копировать',
    'Order': 'Заказ',
    'for': 'для',
    'Amount': 'Сумма',
    'Recipient': 'Получатель',
    'IBAN': 'IBAN',
    'Bank': 'Банк',
    'BIC / SWIFT': 'BIC / SWIFT',
    'Purpose / reference': 'Назначение платежа',
    "Write only the code {code} into the purpose of the transfer. Without it we can't match your payment.":
      'Укажите в назначении платежа только код {code}. Без него мы не сможем найти ваш платёж.',
    'Waiting for your transfer. We check the bank by hand, usually within 24 hours. Keep this page or the code.':
      'Ждём ваш перевод. Мы проверяем банк вручную, обычно в течение 24 часов. Сохраните эту страницу или код.',
    'in crypto': 'в криптовалюте',
    'Pay with @CryptoBot': 'Оплатить через @CryptoBot',
    'Waiting for the payment. This page updates by itself.': 'Ждём оплату. Страница обновится сама.',
    'Payment received. You are still in the game: leave it (close the game or go back to the server selection) and wait here a few seconds until it says Done. Then log in again.':
      'Оплата получена. Вы ещё в игре: выйдите из неё (закройте игру или вернитесь к выбору сервера) и подождите здесь несколько секунд, пока не появится «Готово». Затем снова войдите.',
    'Payment received. The VIP status is being given…': 'Оплата получена. VIP-статус выдаётся…',
    'until {date}': 'до {date}',
    'Done! The account of {character} is VIP': 'Готово! Аккаунт персонажа {character} получил VIP',
    'Thank you for your support!': 'Спасибо за поддержку!',
    'The invoice has expired without a payment. Start a new order.': 'Срок счёта истёк без оплаты. Создайте новый заказ.',
    'This order was cancelled.': 'Этот заказ отменён.',
    'We are checking this order. If it takes long, contact us with the order code.': 'Мы проверяем этот заказ. Если это затянется, свяжитесь с нами и укажите код заказа.',
    'Start a new order': 'Создать новый заказ',
    'Enter the name of your character.': 'Введите имя вашего персонажа.',
    'Choose a package.': 'Выберите пакет.',
    'Choose a payment method.': 'Выберите способ оплаты.',
    "Cheaper packages can't be paid this way, because the payment service has a minimum amount. Choose another payment method for them.":
      'Более дешёвые пакеты так оплатить нельзя: у платёжного сервиса есть минимальная сумма. Для них выберите другой способ оплаты.',
    "This package can't be paid this way. Choose another payment method.": 'Этот пакет так оплатить нельзя. Выберите другой способ оплаты.',
    'The game server is not reachable right now. Please try again later.': 'Игровой сервер сейчас недоступен. Попробуйте позже.',
    'There is no character with this name. Check the spelling, upper and lower case included.':
      'Персонажа с таким именем нет. Проверьте написание, включая заглавные и строчные буквы.',
    'The crypto payment is not available right now. Please try again later.': 'Оплата криптовалютой сейчас недоступна. Попробуйте позже.',
    'Continue': 'Продолжить',
    'Magic Backpack': 'Магический рюкзак',
    '+{rows} inventory rows for this character': '+{rows} рядов инвентаря для этого персонажа',
    'Payment received. The Magic Backpack is being given…': 'Оплата получена. Магический рюкзак выдаётся…',
    "Done! The inventory of {character} is larger now: it's no item, the new rows are already open. In the game, press K (or the expand button of the inventory) to see them; if you were in the game, select the character again first.":
      'Готово! Инвентарь персонажа {character} стал больше: это не предмет, новые ряды уже открыты. В игре нажмите K (или кнопку расширения инвентаря), чтобы их увидеть; если вы были в игре, сначала выберите персонажа заново.',
    'This character already has the largest inventory.': 'У этого персонажа уже самый большой инвентарь.',
    "This character can't take that many Magic Backpacks anymore.": 'Этот персонаж не может получить столько Магических рюкзаков.',
  };

  const t = (text) => russian && Object.hasOwn(translations, text) ? translations[text] : text;
  const number = (value) => numbers.format(value ?? 0);
  const page = (path) => russian ? '/ru' + path : path;
  const playerLabel = (count) => russian
    ? { one: 'игрок онлайн', few: 'игрока онлайн', many: 'игроков онлайн', other: 'игрока онлайн' }[plurals.select(count)]
    : count === 1 ? 'player online' : 'players online';

  function registrationError(error, fallback) {
    if (!russian) return error || fallback;
    if (Object.hasOwn(translations, error)) return t(error);

    // The registration API includes a wait in these two limit messages.
    const limit = /^You have already created (\d+) accounts today\. Try again in (.+)\.$/.exec(error);
    const cooldown = /^You have just created an account\. Try again in (.+)\.$/.exec(error);
    if (limit || cooldown) {
      const duration = (limit ? limit[2] : cooldown[1])
        .replace('a minute', '1 мин').replace(' h ', ' ч ').replace(' min', ' мин');
      return limit
        ? `Достигнут дневной лимит регистрации (${number(limit[1])}). Повторите попытку через ${duration}.`
        : `Вы только что создали аккаунт. Повторите попытку через ${duration}.`;
    }
    return t(fallback);
  }

  return { russian, t, number, page, playerLabel, registrationError };
})();
