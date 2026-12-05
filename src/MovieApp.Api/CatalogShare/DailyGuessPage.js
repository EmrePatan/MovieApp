(function () {
  'use strict';

  var API = '/api/public/daily-guess';
  var PLAYER_HEADER = 'X-Daily-Player';
  var STORAGE_PLAYER = 'mc_daily_player';
  var STORAGE_STATS = 'mc_daily_stats';
  var SEARCH_DELAY_MS = 250;
  var MAX_GUESSES = 6;
  var SQUARE = { wrong: '🟥', skipped: '⬜', correct: '🟩', unused: '⬛' };

  var COPY = {
    en: {
      title: 'Movie of the Day',
      number: 'No. {n}',
      intro: 'One film a day, the same for everyone. Each wrong guess or skip shows a new clue.',
      loading: 'Loading…',
      clue: 'Clue {n}',
      sceneAlt: 'A heavily blurred scene from the film',
      sceneMissing: 'The picture could not be loaded.',
      decade: '{decade}s',
      minutes: '{n} min',
      inputLabel: 'Which film is it?',
      inputHint: 'Type a title',
      guess: 'Guess',
      skip: 'Skip and show the next clue',
      lastClue: 'Give up',
      pickFirst: 'Pick a film from the list.',
      alreadyGuessed: 'You already guessed that film.',
      won: 'You got it!',
      wonIn: 'Solved in {n} of {max}.',
      lost: 'Not this time.',
      answerWas: 'The film was',
      openFilm: 'Details',
      share: 'Share result',
      copied: 'Result copied.',
      shareFailed: 'Could not share. Select the text above and copy it.',
      next: 'Next film in {time}',
      played: 'Played',
      winRate: 'Win %',
      streak: 'Streak',
      best: 'Best',
      getApp: 'Get the app',
      shareTitle: 'Movie Cave Daily',
      shareLine: 'Movie Cave Daily #{n} {score}/{max}',
      busy: 'Too many requests. Wait a moment and try again.',
      error: 'Something went wrong. Please try again.',
      unavailable: 'Today’s film is not ready yet. Try again soon.',
      clock: 'Your device clock looks wrong, so today’s puzzle cannot be loaded.',
      noResults: 'No films found.',
      noscript: 'This game needs JavaScript.'
    },
    tr: {
      title: 'Günün Filmi',
      number: 'No. {n}',
      intro: 'Her gün herkese aynı bir film. Her yanlış tahmin ya da geçilen hak yeni bir ipucu açar.',
      loading: 'Yükleniyor…',
      clue: 'İpucu {n}',
      sceneAlt: 'Filmden çok bulanık bir sahne',
      sceneMissing: 'Resim yüklenemedi.',
      decade: '{decade}’ler',
      minutes: '{n} dk',
      inputLabel: 'Hangi film?',
      inputHint: 'Bir film adı yaz',
      guess: 'Tahmin et',
      skip: 'Geç ve sonraki ipucunu aç',
      lastClue: 'Pes et',
      pickFirst: 'Listeden bir film seç.',
      alreadyGuessed: 'Bu filmi zaten tahmin ettin.',
      won: 'Bildin!',
      wonIn: '{max} hakkın {n}. sırasında bildin.',
      lost: 'Bu sefer olmadı.',
      answerWas: 'Film',
      openFilm: 'Detaylar',
      share: 'Sonucu paylaş',
      copied: 'Sonuç kopyalandı.',
      shareFailed: 'Paylaşılamadı. Yukarıdaki metni seçip kopyala.',
      next: 'Sonraki film {time} sonra',
      played: 'Oynanan',
      winRate: 'Kazanma %',
      streak: 'Seri',
      best: 'En iyi',
      getApp: 'Uygulamayı indir',
      shareTitle: 'Movie Cave Günlük',
      shareLine: 'Movie Cave Günlük #{n} {score}/{max}',
      busy: 'Çok fazla istek. Biraz bekleyip tekrar dene.',
      error: 'Bir sorun oluştu. Lütfen tekrar dene.',
      unavailable: 'Bugünün filmi henüz hazır değil. Birazdan tekrar dene.',
      clock: 'Cihaz saatin yanlış görünüyor, bu yüzden bugünün bulmacası yüklenemiyor.',
      noResults: 'Film bulunamadı.',
      noscript: 'Bu oyun JavaScript gerektirir.'
    }
  };

  var lang = document.documentElement.lang === 'tr' ? 'tr' : 'en';
  var t = COPY[lang];

  var game = document.getElementById('game');
  var imageBase = game.getAttribute('data-image-base') || '';
  var el = {
    notice: document.getElementById('notice'),
    title: document.getElementById('title'),
    subtitle: document.getElementById('subtitle'),
    slots: document.getElementById('slots'),
    clues: document.getElementById('clues'),
    play: document.getElementById('play'),
    form: document.getElementById('guess-form'),
    label: document.getElementById('guess-label'),
    input: document.getElementById('guess-input'),
    suggestions: document.getElementById('suggestions'),
    submit: document.getElementById('guess-submit'),
    skip: document.getElementById('skip'),
    past: document.getElementById('past-guesses'),
    result: document.getElementById('result')
  };

  var state = null;
  var currentDate = null;
  var selected = null; // { movieId, title }
  var suggestionItems = [];
  var activeIndex = -1;
  var searchTimer = null;
  var searchToken = 0;
  var busy = false;
  var countdownTimer = null;
  var memoryKey = null;

  // ---- storage (may be blocked: private mode, blocked site data) ----

  function readStorage(name) {
    try { return window.localStorage.getItem(name); } catch (e) { return null; }
  }

  function writeStorage(name, value) {
    try { window.localStorage.setItem(name, value); } catch (e) { /* the game still works, it just forgets */ }
  }

  function playerKey() {
    var stored = readStorage(STORAGE_PLAYER);
    if (stored && /^[A-Za-z0-9_-]{16,64}$/.test(stored)) { return stored; }
    if (memoryKey) { return memoryKey; }

    var bytes = new Uint8Array(24);
    if (window.crypto && window.crypto.getRandomValues) {
      window.crypto.getRandomValues(bytes);
    } else {
      for (var i = 0; i < bytes.length; i++) { bytes[i] = Math.floor(Math.random() * 256); }
    }

    var text = '';
    for (var j = 0; j < bytes.length; j++) { text += String.fromCharCode(bytes[j]); }
    memoryKey = window.btoa(text).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    writeStorage(STORAGE_PLAYER, memoryKey);
    return memoryKey;
  }

  // ---- dates: the player's own calendar day names the puzzle ----

  function pad(value) { return value < 10 ? '0' + value : String(value); }

  function dateLabel(date) {
    return date.getFullYear() + '-' + pad(date.getMonth() + 1) + '-' + pad(date.getDate());
  }

  function previousDayLabel(label) {
    var parts = label.split('-');
    return dateLabel(new Date(Number(parts[0]), Number(parts[1]) - 1, Number(parts[2]) - 1));
  }

  function format(template, values) {
    return template.replace(/\{(\w+)\}/g, function (match, key) {
      return values && values[key] !== undefined ? values[key] : match;
    });
  }

  function displayName(type, code) {
    if (!code) { return ''; }
    try {
      var names = new Intl.DisplayNames([lang], { type: type });
      return names.of(type === 'region' ? code.toUpperCase() : code) || code;
    } catch (e) {
      return code;
    }
  }

  // ---- api ----

  function request(method, path, body) {
    var headers = { 'Accept': 'application/json' };
    headers[PLAYER_HEADER] = playerKey();
    if (body) { headers['Content-Type'] = 'application/json'; }

    return window.fetch(API + path, {
      method: method,
      headers: headers,
      body: body ? JSON.stringify(body) : undefined,
      cache: 'no-store',
      credentials: 'omit'
    }).then(function (response) {
      return response.json().catch(function () { return {}; }).then(function (data) {
        if (response.ok) { return data; }
        var error = new Error('http ' + response.status);
        error.status = response.status;
        error.code = data && data.code;
        throw error;
      });
    });
  }

  function describeError(error) {
    if (error.status === 429) { return t.busy; }
    if (error.status === 503) { return t.unavailable; }
    if (error.code === 'DAILY_GUESS_DATE_NOT_PLAYABLE') { return t.clock; }
    if (error.code === 'DAILY_GUESS_DUPLICATE_GUESS') { return t.alreadyGuessed; }
    return t.error;
  }

  function setNotice(message) { el.notice.textContent = message || ''; }

  // ---- stats (kept on this device only) ----

  function loadStats() {
    try {
      var parsed = JSON.parse(readStorage(STORAGE_STATS) || 'null');
      if (parsed && typeof parsed.played === 'number') { return parsed; }
    } catch (e) { /* fall through to a fresh record */ }
    return { played: 0, wins: 0, streak: 0, best: 0, last: '', lastWin: '' };
  }

  function recordFinished(finishedState) {
    var stats = loadStats();
    if (stats.last === finishedState.date) { return stats; }

    stats.played += 1;
    stats.last = finishedState.date;
    if (finishedState.status === 'won') {
      stats.wins += 1;
      stats.streak = stats.lastWin === previousDayLabel(finishedState.date) ? stats.streak + 1 : 1;
      stats.lastWin = finishedState.date;
      stats.best = Math.max(stats.best, stats.streak);
    } else {
      stats.streak = 0;
    }

    writeStorage(STORAGE_STATS, JSON.stringify(stats));
    return stats;
  }

  // ---- share text: colours only, never the film ----

  function shareText(finishedState) {
    var squares = '';
    for (var i = 0; i < MAX_GUESSES; i++) {
      var entry = finishedState.guesses[i];
      squares += entry ? SQUARE[entry.result] : SQUARE.unused;
    }

    var score = finishedState.status === 'won' ? String(finishedState.guesses.length) : 'X';
    var line = format(t.shareLine, { n: finishedState.number, score: score, max: finishedState.maxGuesses });
    return line + '\n' + squares + '\n' + window.location.origin + '/daily';
  }

  // ---- rendering ----

  function clear(node) { while (node.firstChild) { node.removeChild(node.firstChild); } }

  function make(tag, className, text) {
    var node = document.createElement(tag);
    if (className) { node.className = className; }
    if (text !== undefined) { node.textContent = text; }
    return node;
  }

  function renderSlots() {
    clear(el.slots);
    for (var i = 0; i < state.maxGuesses; i++) {
      var entry = state.guesses[i];
      var item = make('li');
      if (entry) {
        item.className = entry.result;
      } else if (state.status === 'inProgress' && i === state.guesses.length) {
        item.className = 'current';
      }
      el.slots.appendChild(item);
    }

    el.slots.setAttribute('aria-label', state.guesses.length + ' / ' + state.maxGuesses);
  }

  function clueNode(clue, isNewest) {
    var node = make('article', isNewest ? 'clue newest' : 'clue');
    node.appendChild(make('p', 'label', format(t.clue, { n: clue.stage })));

    if (clue.kind === 'scene') {
      if (clue.imageDataUri && clue.imageDataUri.indexOf('data:image/jpeg;base64,') === 0) {
        var image = make('img');
        image.src = clue.imageDataUri;
        image.alt = t.sceneAlt;
        node.appendChild(image);
      } else {
        node.appendChild(make('p', 'missing', t.sceneMissing));
      }
    } else if (clue.kind === 'genres') {
      var parts = (clue.values || []).slice();
      if (clue.number) { parts.push(format(t.decade, { decade: clue.number })); }
      node.appendChild(make('p', 'value', parts.join(' · ')));
    } else if (clue.kind === 'facts') {
      var facts = [];
      if (clue.countryCode) { facts.push(displayName('region', clue.countryCode)); }
      if (clue.languageCode) { facts.push(displayName('language', clue.languageCode)); }
      if (clue.number) { facts.push(format(t.minutes, { n: clue.number })); }
      node.appendChild(make('p', 'value', facts.join(' · ')));
    } else if (clue.kind === 'cast') {
      node.appendChild(make('p', 'value', (clue.values || []).join(', ')));
    } else if (clue.kind === 'plot') {
      if (clue.text) { node.appendChild(make('p', 'value', clue.text)); }
      if (clue.number) { node.appendChild(make('p', 'value muted small', String(clue.number))); }
    }

    return node;
  }

  function renderClues() {
    clear(el.clues);
    var finished = state.status !== 'inProgress';
    state.clues.forEach(function (clue, index) {
      el.clues.appendChild(clueNode(clue, !finished && index === state.clues.length - 1));
    });
  }

  function renderPastGuesses() {
    clear(el.past);
    state.guesses.forEach(function (entry) {
      var item = make('li');
      item.appendChild(make('span', 'mark', entry.result === 'skipped' ? '—' : entry.result === 'correct' ? '✓' : '✕'));
      var label = entry.result === 'skipped'
        ? t.skip
        : entry.title + (entry.year ? ' (' + entry.year + ')' : '');
      item.appendChild(make('span', entry.result === 'skipped' ? 'muted' : '', label));
      el.past.appendChild(item);
    });
  }

  function renderResult() {
    clear(el.result);
    var stats = recordFinished(state);
    var won = state.status === 'won';

    el.result.appendChild(make('h2', '', won ? t.won : t.lost));
    if (won) {
      el.result.appendChild(make('p', 'muted', format(t.wonIn, { n: state.guesses.length, max: state.maxGuesses })));
    }

    if (state.answer) {
      var answer = make('div', 'answer');
      if (state.answer.posterPath && imageBase) {
        var poster = make('img');
        poster.src = imageBase + state.answer.posterPath;
        poster.alt = '';
        answer.appendChild(poster);
      }

      var info = make('div');
      info.appendChild(make('p', 'muted small', t.answerWas));
      info.appendChild(make('p', '', state.answer.title + (state.answer.year ? ' (' + state.answer.year + ')' : '')));
      var link = make('a', '', t.openFilm);
      link.href = '/movie/' + encodeURIComponent(state.answer.movieId);
      info.appendChild(link);
      answer.appendChild(info);
      el.result.appendChild(answer);
    }

    var preview = make('pre', 'share-preview', shareText(state));
    preview.id = 'share-preview';
    el.result.appendChild(preview);

    var shareButton = make('button', 'primary', t.share);
    shareButton.type = 'button';
    shareButton.addEventListener('click', function () { share(); });
    el.result.appendChild(shareButton);

    var statsRow = make('div', 'stats');
    [
      [stats.played, t.played],
      [stats.played ? Math.round((stats.wins / stats.played) * 100) : 0, t.winRate],
      [stats.streak, t.streak],
      [stats.best, t.best]
    ].forEach(function (pair) {
      var cell = make('div');
      cell.appendChild(make('strong', '', String(pair[0])));
      cell.appendChild(make('span', 'muted small', pair[1]));
      statsRow.appendChild(cell);
    });
    el.result.appendChild(statsRow);

    var countdown = make('p', 'muted small');
    countdown.id = 'countdown';
    countdown.style.textAlign = 'center';
    countdown.style.marginTop = '0.8rem';
    el.result.appendChild(countdown);

    var appLink = make('a', 'button secondary', t.getApp);
    appLink.href = '/';
    appLink.style.marginTop = '0.8rem';
    el.result.appendChild(appLink);

    startCountdown();
  }

  function render() {
    el.title.textContent = t.title;
    el.subtitle.textContent = format(t.number, { n: state.number });
    renderSlots();
    renderClues();
    renderPastGuesses();

    var finished = state.status !== 'inProgress';
    el.play.hidden = finished;
    el.result.hidden = !finished;
    el.past.hidden = state.guesses.length === 0;

    if (finished) {
      renderResult();
    } else {
      stopCountdown();
      el.skip.textContent = state.guesses.length >= state.maxGuesses - 1 ? t.lastClue : t.skip;
    }
  }

  // ---- countdown to the player's next local midnight ----

  function stopCountdown() {
    if (countdownTimer) { window.clearInterval(countdownTimer); countdownTimer = null; }
  }

  function startCountdown() {
    stopCountdown();
    function tick() {
      var node = document.getElementById('countdown');
      if (!node) { stopCountdown(); return; }

      var now = new Date();
      var midnight = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1, 0, 0, 0, 0);
      var seconds = Math.max(0, Math.round((midnight.getTime() - now.getTime()) / 1000));
      if (seconds === 0 || dateLabel(now) !== currentDate) {
        stopCountdown();
        load();
        return;
      }

      var time = pad(Math.floor(seconds / 3600)) + ':' + pad(Math.floor((seconds % 3600) / 60)) + ':' + pad(seconds % 60);
      node.textContent = format(t.next, { time: time });
    }

    tick();
    countdownTimer = window.setInterval(tick, 1000);
  }

  // ---- sharing ----

  function share() {
    var text = shareText(state);
    if (navigator.share) {
      navigator.share({ title: t.shareTitle, text: text }).catch(function (error) {
        if (error && error.name === 'AbortError') { return; }
        copyText(text);
      });
      return;
    }

    copyText(text);
  }

  function copyText(text) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(
        function () { setNotice(t.copied); },
        function () { setNotice(t.shareFailed); });
      return;
    }

    setNotice(t.shareFailed);
  }

  // ---- loading and playing ----

  function load() {
    var label = dateLabel(new Date());
    currentDate = label;
    setNotice('');
    return request('GET', '?date=' + encodeURIComponent(label)).then(function (loaded) {
      state = loaded;
      render();
    }, function (error) {
      setNotice(describeError(error));
    });
  }

  function send(path, body) {
    if (busy) { return; }
    busy = true;
    setNotice('');
    el.submit.disabled = true;
    el.skip.disabled = true;
    request('POST', path, body).then(function (updated) {
      state = updated;
      selected = null;
      el.input.value = '';
      closeSuggestions();
      render();
    }, function (error) {
      setNotice(describeError(error));
    }).then(function () {
      busy = false;
      el.skip.disabled = false;
      el.submit.disabled = !selected;
      if (state && state.status === 'inProgress') { el.input.focus(); }
    });
  }

  // ---- guess box with suggestions ----

  function closeSuggestions() {
    suggestionItems = [];
    activeIndex = -1;
    clear(el.suggestions);
    el.suggestions.hidden = true;
    el.input.setAttribute('aria-expanded', 'false');
    el.input.removeAttribute('aria-activedescendant');
  }

  function highlight(index) {
    activeIndex = index;
    var nodes = el.suggestions.children;
    for (var i = 0; i < nodes.length; i++) {
      nodes[i].setAttribute('aria-selected', i === index ? 'true' : 'false');
    }

    if (index >= 0 && nodes[index]) {
      el.input.setAttribute('aria-activedescendant', nodes[index].id);
      nodes[index].scrollIntoView({ block: 'nearest' });
    } else {
      el.input.removeAttribute('aria-activedescendant');
    }
  }

  function choose(item) {
    selected = item;
    el.input.value = item.title + (item.year ? ' (' + item.year + ')' : '');
    el.submit.disabled = false;
    closeSuggestions();
    el.input.focus();
  }

  function showSuggestions(items) {
    suggestionItems = items;
    clear(el.suggestions);
    if (!items.length) {
      var empty = make('li', 'muted', t.noResults);
      empty.setAttribute('role', 'presentation');
      el.suggestions.appendChild(empty);
    }

    items.forEach(function (item, index) {
      var row = make('li');
      row.id = 'suggestion-' + index;
      row.setAttribute('role', 'option');
      row.setAttribute('aria-selected', 'false');
      row.appendChild(make('span', '', item.title));
      if (item.year) { row.appendChild(make('span', 'year', String(item.year))); }
      row.addEventListener('mousedown', function (event) { event.preventDefault(); choose(item); });
      el.suggestions.appendChild(row);
    });

    el.suggestions.hidden = false;
    el.input.setAttribute('aria-expanded', 'true');
    activeIndex = -1;
  }

  function search(query) {
    var token = ++searchToken;
    request('GET', '/search?q=' + encodeURIComponent(query)).then(function (data) {
      if (token !== searchToken) { return; }
      var taken = {};
      state.guesses.forEach(function (entry) { if (entry.movieId) { taken[entry.movieId] = true; } });
      showSuggestions((data.items || []).filter(function (item) { return !taken[item.movieId]; }));
    }, function (error) {
      if (token === searchToken) { setNotice(describeError(error)); }
    });
  }

  el.input.addEventListener('input', function () {
    selected = null;
    el.submit.disabled = true;
    window.clearTimeout(searchTimer);
    var query = el.input.value.trim();
    if (query.length < 2) { searchToken++; closeSuggestions(); return; }
    searchTimer = window.setTimeout(function () { search(query); }, SEARCH_DELAY_MS);
  });

  el.input.addEventListener('keydown', function (event) {
    if (el.suggestions.hidden || !suggestionItems.length) { return; }
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      highlight((activeIndex + 1) % suggestionItems.length);
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      highlight((activeIndex - 1 + suggestionItems.length) % suggestionItems.length);
    } else if (event.key === 'Enter' && activeIndex >= 0) {
      event.preventDefault();
      choose(suggestionItems[activeIndex]);
    } else if (event.key === 'Escape') {
      closeSuggestions();
    }
  });

  el.input.addEventListener('blur', function () { window.setTimeout(closeSuggestions, 120); });

  el.form.addEventListener('submit', function (event) {
    event.preventDefault();
    if (!selected) { setNotice(t.pickFirst); return; }
    send('/guess', { date: currentDate, movieId: selected.movieId });
  });

  el.skip.addEventListener('click', function () {
    send('/skip', { date: currentDate });
  });

  // ---- start ----

  el.label.textContent = t.inputLabel;
  el.input.placeholder = t.inputHint;
  el.submit.textContent = t.guess;
  el.submit.disabled = true;
  el.title.textContent = t.title;
  el.subtitle.textContent = t.intro;
  setNotice(t.loading);
  load();

  // A tab left open across midnight should move on to the new day when it comes back.
  document.addEventListener('visibilitychange', function () {
    if (!document.hidden && currentDate && dateLabel(new Date()) !== currentDate) { load(); }
  });
})();
