(function () {
  'use strict';

  var POLL_MS = 3000;
  var SWIPE_PX = 90;
  var COPY = {
    en: {
      loading: 'Loading…',
      gone: 'This room does not exist or has expired.',
      joinTitle: 'What should we watch tonight?',
      joinHint: 'Swipe the same films. What everyone likes is your match.',
      people: '{count} in the room',
      yourName: 'Your name',
      platforms: 'Your streaming services (optional)',
      privacy: 'Others see your name, your progress and the matches. They never see your individual votes. People in the room can share the result: a shared picture or message includes your name. In a Movie Cave feed post you are only counted as a friend, unless you agree in the app to be named.',
      join: 'Join',
      nameRequired: 'Enter a name.',
      full: 'This room is full.',
      closed: 'Voting has already started, so nobody else can join.',
      lobbyTitle: 'Waiting for the host to start',
      you: 'you',
      host: 'host',
      leave: 'Leave room',
      like: 'Like',
      skip: 'Skip',
      progress: '{done} / {total}',
      matches: 'Matches',
      waiting: 'Done! Waiting for the others.',
      resultsTitle: 'Results',
      noMatch: 'No film was liked by everyone.',
      closest: 'Closest picks',
      likes: '{likes} of {total} liked it',
      error: 'Something went wrong. Retrying…',
      busy: 'Too many requests. Waiting a moment…',
      anyService: 'Nobody picked a service, so films from any subscription service in this region are shown.'
    },
    tr: {
      loading: 'Yükleniyor…',
      gone: 'Bu oda yok ya da süresi dolmuş.',
      joinTitle: 'Bu akşam ne izleyelim?',
      joinHint: 'Aynı filmleri kaydırın. Herkesin beğendiği film eşleşmedir.',
      people: 'Odada {count} kişi',
      yourName: 'Adın',
      platforms: 'Abone olduğun platformlar (isteğe bağlı)',
      privacy: 'Diğerleri adını, ilerlemeni ve eşleşmeleri görür. Tek tek oylarını görmez. Odadakiler sonucu paylaşabilir: görsel ve metin paylaşımında adın yer alır. Movie Cave akış gönderisinde ise uygulamadan izin vermedikçe yalnız "arkadaş" olarak sayılırsın.',
      join: 'Katıl',
      nameRequired: 'Bir ad yaz.',
      full: 'Bu oda dolu.',
      closed: 'Oylama başladı; artık katılım kapalı.',
      lobbyTitle: 'Ev sahibinin başlatması bekleniyor',
      you: 'sen',
      host: 'ev sahibi',
      leave: 'Odadan ayrıl',
      like: 'Beğendim',
      skip: 'Geç',
      progress: '{done} / {total}',
      matches: 'Eşleşmeler',
      waiting: 'Bitirdin! Diğerleri bekleniyor.',
      resultsTitle: 'Sonuç',
      noMatch: 'Herkesin beğendiği bir film çıkmadı.',
      closest: 'En yakınlar',
      likes: '{total} kişiden {likes} beğendi',
      error: 'Bir sorun oluştu. Yeniden deneniyor…',
      busy: 'Çok fazla istek. Biraz bekleniyor…',
      anyService: 'Kimse platform seçmedi; bölgendeki tüm abonelik platformlarının filmleri gösterilir.'
    }
  };

  // Same rules as the app's platform picker (watch-platforms.ts): well-known services first, and
  // services whose catalog data is nearly empty in a region are left out.
  var LEADING_PROVIDER_IDS = [8, 119, 337, 1899, 350, 1904, 1826, 11, 283];
  var SPARSE_PROVIDER_IDS_BY_REGION = { TR: [1791, 2235, 342, 1833, 1905] };

  function platformOptions(providers) {
    var sparse = SPARSE_PROVIDER_IDS_BY_REGION[state && state.region] || [];
    function rank(provider) {
      var index = LEADING_PROVIDER_IDS.indexOf(provider.providerId);
      return index === -1 ? LEADING_PROVIDER_IDS.length : index;
    }

    return providers
      .filter(function (provider) { return sparse.indexOf(provider.providerId) === -1; })
      .sort(function (left, right) {
        return rank(left) - rank(right) ||
          left.displayPriority - right.displayPriority ||
          left.name.localeCompare(right.name);
      });
  }

  var text = COPY[document.documentElement.lang] || COPY.en;
  var root = document.getElementById('room');
  var notice = document.getElementById('notice');
  var token = root.getAttribute('data-token');
  var apiBase = '/watch-api/' + encodeURIComponent(token);
  var imageBase = root.getAttribute('data-image-base');
  var storageName = 'mc-watch:' + token;

  var state = null;
  var gone = false;
  var renderedKey = '';
  var pendingVotes = {};
  var voteChain = Promise.resolve();
  var timer = null;
  var requestSequence = 0;
  var appliedSequence = 0;

  function readStored() {
    try { return window.localStorage.getItem(storageName); } catch (e) { return null; }
  }

  function createKey() {
    var bytes = new Uint8Array(32);
    window.crypto.getRandomValues(bytes);
    var raw = '';
    for (var i = 0; i < bytes.length; i++) { raw += String.fromCharCode(bytes[i]); }
    return window.btoa(raw).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  }

  // Kept before the first join request, so retrying a lost response does not take a second seat.
  var participantKey = readStored();
  if (!participantKey) {
    participantKey = createKey();
    try { window.localStorage.setItem(storageName, participantKey); } catch (e) { /* memory only */ }
  }

  function format(template, values) {
    return template.replace(/\{(\w+)\}/g, function (_, name) { return String(values[name]); });
  }

  // All user and catalog text goes through textContent, never innerHTML.
  function el(tag, className, content) {
    var node = document.createElement(tag);
    if (className) { node.className = className; }
    if (content !== undefined && content !== null) { node.textContent = content; }
    return node;
  }

  function button(label, className, onClick) {
    var node = el('button', className, label);
    node.type = 'button';
    node.addEventListener('click', onClick);
    return node;
  }

  function request(method, path, body) {
    var headers = { 'X-Watch-Participant': participantKey, Accept: 'application/json' };
    var options = { method: method, headers: headers, cache: 'no-store' };
    if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
      options.body = JSON.stringify(body);
    }

    return window.fetch(apiBase + path, options).then(function (response) {
      if (response.status === 204) { return null; }
      return response.json().catch(function () { return null; }).then(function (data) {
        if (response.ok) { return data; }
        var error = new Error((data && data.detail) || 'HTTP ' + response.status);
        error.status = response.status;
        throw error;
      });
    });
  }

  /** Applies a room response unless a newer one has already been shown. */
  function apply(sequence, room) {
    if (!room || sequence < appliedSequence) { return; }
    appliedSequence = sequence;
    state = room;
    render();
  }

  function showError(error) {
    if (error.status === 404) {
      gone = true;
      state = null;
      render();
      return;
    }

    notice.textContent = error.status === 429 ? text.busy : text.error;
  }

  function refresh() {
    var sequence = ++requestSequence;
    return request('GET', '').then(function (room) {
      notice.textContent = '';
      apply(sequence, room);
    }, showError);
  }

  function schedule() {
    window.clearTimeout(timer);
    if (gone || document.hidden || (state && state.status === 'Completed')) { return; }
    timer = window.setTimeout(function () { refresh().then(schedule); }, POLL_MS);
  }

  function screenOf() {
    if (gone) { return 'gone'; }
    if (!state) { return 'loading'; }
    if (!state.isMember) {
      if (state.status !== 'Lobby') { return 'closed'; }
      return state.isFull ? 'full' : 'join';
    }

    if (state.status === 'Lobby') { return 'lobby'; }
    if (state.status === 'Completed') { return 'results'; }
    return nextCandidate() ? 'vote' : 'waiting';
  }

  function votedPositions() {
    var voted = {};
    state.myVotes.forEach(function (vote) { voted[vote.position] = true; });
    Object.keys(pendingVotes).forEach(function (position) { voted[position] = true; });
    return voted;
  }

  function nextCandidate() {
    var voted = votedPositions();
    for (var i = 0; i < state.candidates.length; i++) {
      if (!voted[state.candidates[i].position]) { return state.candidates[i]; }
    }

    return null;
  }

  function candidateAt(position) {
    return state.candidates.filter(function (c) { return c.position === position; })[0];
  }

  // The join form is built once per screen so that polling never wipes what is being typed.
  function keyOf(screen) {
    if (screen === 'join' || screen === 'full' || screen === 'closed' || screen === 'gone') { return screen; }
    if (screen === 'loading') { return screen; }
    var card = screen === 'vote' ? nextCandidate().position : '';
    return JSON.stringify([screen, card, state.participants, state.matches, state.nearMatches]);
  }

  function render() {
    var screen = screenOf();
    var key = keyOf(screen);
    if (key === renderedKey) { return; }
    renderedKey = key;
    root.textContent = '';

    if (screen === 'loading') { root.appendChild(el('p', 'muted', text.loading)); }
    if (screen === 'gone') { message(text.gone); }
    if (screen === 'full') { message(text.full); }
    if (screen === 'closed') { message(text.closed); }
    if (screen === 'join') { renderJoin(); }
    if (screen === 'lobby') { renderLobby(); }
    if (screen === 'vote') { renderVote(); }
    if (screen === 'waiting') { renderWaiting(); }
    if (screen === 'results') { renderResults(); }
  }

  function message(content) {
    root.appendChild(el('h1', null, content));
  }

  function renderJoin() {
    root.appendChild(el('h1', null, text.joinTitle));
    root.appendChild(el('p', 'muted', text.joinHint));
    root.appendChild(el('p', 'muted', format(text.people, { count: state.participantCount })));

    var form = el('form');
    var label = el('label', null, text.yourName);
    var input = el('input');
    input.type = 'text';
    input.maxLength = 20;
    input.autocomplete = 'nickname';
    input.required = true;
    label.appendChild(input);
    form.appendChild(label);

    var fieldset = el('fieldset', 'platforms');
    fieldset.appendChild(el('legend', null, text.platforms));
    var list = el('div', 'chips');
    fieldset.appendChild(list);
    fieldset.hidden = true;
    form.appendChild(fieldset);
    form.appendChild(el('p', 'muted small', text.privacy));

    var error = el('p', 'error');
    error.setAttribute('role', 'alert');
    form.appendChild(error);
    var submit = el('button', 'primary', text.join);
    submit.type = 'submit';
    form.appendChild(submit);

    form.addEventListener('submit', function (event) {
      event.preventDefault();
      var name = input.value.trim();
      if (!name) { error.textContent = text.nameRequired; return; }
      var providerIds = Array.prototype.map.call(
        list.querySelectorAll('input:checked'),
        function (box) { return Number(box.value); });
      submit.disabled = true;
      error.textContent = '';
      var sequence = ++requestSequence;
      request('POST', '/join', { displayName: name, providerIds: providerIds }).then(function (room) {
        apply(sequence, room);
        schedule();
      }, function (failure) {
        submit.disabled = false;
        if (failure.status === 404) { showError(failure); return; }
        error.textContent = failure.status === 429 ? text.busy : failure.message;
        refresh();
      });
    });
    root.appendChild(form);

    request('GET', '/providers').then(function (data) {
      platformOptions(data.providers || []).slice(0, 24).forEach(function (provider) {
        var chip = el('label', 'chip');
        var box = el('input');
        box.type = 'checkbox';
        box.value = String(provider.providerId);
        box.addEventListener('change', function () {
          if (list.querySelectorAll('input:checked').length > 20) { box.checked = false; }
        });
        chip.appendChild(box);
        chip.appendChild(el('span', null, provider.name));
        list.appendChild(chip);
      });
      fieldset.hidden = list.children.length === 0;
    }, function () { /* Platforms are optional; joining works without the list. */ });
  }

  function participantList(withProgress) {
    var list = el('ul', 'people');
    state.participants.forEach(function (person) {
      var tags = [];
      if (person.isHost) { tags.push(text.host); }
      if (person.isYou) { tags.push(text.you); }
      var item = el('li', null, person.displayName + (tags.length ? ' (' + tags.join(', ') + ')' : ''));
      if (withProgress) {
        item.appendChild(el('span', 'muted', format(text.progress, {
          done: person.votedCount,
          total: state.candidates.length
        })));
      }

      list.appendChild(item);
    });
    return list;
  }

  function renderLobby() {
    root.appendChild(el('h1', null, text.lobbyTitle));
    root.appendChild(participantList(false));
    if (!state.hasPlatformFilter) { root.appendChild(el('p', 'muted small', text.anyService)); }
    var me = state.participants.filter(function (p) { return p.isYou; })[0];
    if (me && !me.isHost) {
      root.appendChild(button(text.leave, 'secondary', function () {
        request('POST', '/leave', {}).then(refresh, showError);
      }));
    }
  }

  function poster(candidate) {
    var url = candidate.posterUrl || '';
    // Catalog items carry the TMDB path; the page gets the image host from the server.
    if (url.charAt(0) === '/') { url = imageBase + url; }
    if (url.indexOf('https://') !== 0) { return el('div', 'poster placeholder', candidate.title); }
    var image = el('img', 'poster');
    image.src = url;
    image.alt = '';
    image.draggable = false;
    return image;
  }

  function filmMeta(candidate) {
    var parts = [];
    if (candidate.year) { parts.push(candidate.year); }
    if (candidate.voteAverage > 0) { parts.push('★ ' + Number(candidate.voteAverage).toFixed(1)); }
    return parts.join(' · ');
  }

  function matchList(positions, title, describe) {
    var section = el('section', 'matches');
    section.setAttribute('role', 'status');
    section.appendChild(el('h2', null, title));
    positions.forEach(function (entry) {
      var candidate = candidateAt(typeof entry === 'number' ? entry : entry.position);
      if (!candidate) { return; }
      var row = el('div', 'row');
      row.appendChild(poster(candidate));
      var body = el('div');
      body.appendChild(el('strong', null, candidate.title));
      body.appendChild(el('p', 'muted small', describe ? describe(entry) : filmMeta(candidate)));
      row.appendChild(body);
      section.appendChild(row);
    });
    return section;
  }

  function renderVote() {
    var candidate = nextCandidate();
    root.appendChild(el('p', 'muted small', format(text.progress, {
      done: Object.keys(votedPositions()).length + 1,
      total: state.candidates.length
    })));

    var card = el('article', 'card');
    card.tabIndex = 0;
    card.appendChild(poster(candidate));
    card.appendChild(el('h2', null, candidate.title));
    card.appendChild(el('p', 'muted', filmMeta(candidate)));
    if (candidate.overview) { card.appendChild(el('p', 'overview', candidate.overview)); }
    root.appendChild(card);

    var actions = el('div', 'actions');
    actions.appendChild(button('✕ ' + text.skip, 'secondary', function () { vote(candidate.position, false); }));
    actions.appendChild(button('♥ ' + text.like, 'primary', function () { vote(candidate.position, true); }));
    root.appendChild(actions);

    card.addEventListener('keydown', function (event) {
      if (event.key === 'ArrowRight') { vote(candidate.position, true); }
      if (event.key === 'ArrowLeft') { vote(candidate.position, false); }
    });

    var startX = null;
    card.addEventListener('pointerdown', function (event) {
      startX = event.clientX;
      card.setPointerCapture(event.pointerId);
    });
    card.addEventListener('pointermove', function (event) {
      if (startX === null) { return; }
      var offset = event.clientX - startX;
      card.style.transform = 'translateX(' + offset + 'px) rotate(' + offset / 25 + 'deg)';
    });
    function release(event) {
      if (startX === null) { return; }
      var offset = event.type === 'pointercancel' ? 0 : event.clientX - startX;
      startX = null;
      card.style.transform = '';
      if (Math.abs(offset) >= SWIPE_PX) { vote(candidate.position, offset > 0); }
    }

    card.addEventListener('pointerup', release);
    card.addEventListener('pointercancel', release);
  }

  function vote(position, liked) {
    if (pendingVotes[position] !== undefined) { return; }
    pendingVotes[position] = liked;
    render();
    // One at a time, so votes reach the server in order.
    voteChain = voteChain.then(function () { return sendVote(position, liked, 0); });
  }

  function sendVote(position, liked, attempt) {
    var sequence = ++requestSequence;
    return request('POST', '/votes', { position: position, liked: liked }).then(function (room) {
      delete pendingVotes[position];
      notice.textContent = '';
      apply(sequence, room);
      schedule();
    }, function (error) {
      var retryable = !error.status || error.status === 429 || error.status >= 500;
      if (retryable && attempt < 5) {
        showError(error);
        return new Promise(function (resolve) { window.setTimeout(resolve, 1000 * (attempt + 1)); })
          .then(function () { return sendVote(position, liked, attempt + 1); });
      }

      // Give the card back so it can be voted again.
      delete pendingVotes[position];
      showError(error);
      renderedKey = '';
      return refresh();
    });
  }

  function renderWaiting() {
    root.appendChild(el('h1', null, text.waiting));
    root.appendChild(participantList(true));
  }

  function renderResults() {
    root.appendChild(el('h1', null, text.resultsTitle));
    if (state.matches.length) {
      root.appendChild(matchList(state.matches, text.matches));
    } else {
      root.appendChild(el('p', null, text.noMatch));
      if (state.nearMatches.length) {
        root.appendChild(matchList(state.nearMatches, text.closest, function (entry) {
          return format(text.likes, { likes: entry.likes, total: state.participantCount });
        }));
      }
    }

    var store = document.getElementById('store-link').cloneNode(true);
    store.removeAttribute('id');
    store.className = 'button primary';
    root.appendChild(store);
  }

  document.addEventListener('visibilitychange', function () {
    if (!document.hidden && !gone) { refresh().then(schedule); } else { window.clearTimeout(timer); }
  });

  render();
  refresh().then(schedule);
})();
