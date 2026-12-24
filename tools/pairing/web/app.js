'use strict';
(function () {
  var texts = {
    ru: {
      setupTitle: 'подключение телефона',
      setup1: 'Откройте панель разработчика Spotify и создайте приложение (Create app), отметив «Web API»:',
      setup2: 'В поле Redirect URI вставьте этот адрес и сохраните:',
      setup3: 'Скопируйте Client ID из настроек приложения и вставьте его ниже. Client Secret не нужен.',
      copy: 'скопировать', copied: 'скопировано', signIn: 'войти в Spotify', waitTitle: 'получаю доступ…',
      doneTitle: 'наведите камеру телефона', doneText: 'На телефоне: Kvarta → «сканировать код». Никому не показывайте этот код: он открывает доступ к вашему Spotify.',
      wifi: 'Не получается отсканировать? Передать по Wi‑Fi',
      wifiText: 'Компьютер и телефон должны быть в одной сети. На телефоне выберите «передать по Wi‑Fi» и введите сюда то, что он покажет.',
      address: 'Адрес телефона', code: 'Код с экрана телефона', sendButton: 'передать', sending: 'Передаю…',
      ok: 'Готово: телефон принял вход. Эту страницу можно закрыть.',
      wrong: 'Телефон не принял код. Проверьте его и попробуйте ещё раз.',
      unreachable: 'Телефон не отвечает. Проверьте адрес и что обе стороны в одной сети Wi‑Fi.',
      badAddress: 'Адрес должен выглядеть так: 192.168.1.23',
      failedTitle: 'не получилось', again: 'начать заново',
      badClient: 'Client ID состоит из 32 символов: цифры и буквы от a до f.',
      denied: 'Вход отменён на странице Spotify.',
      badState: 'Ответ пришёл не на этот запрос. Начните вход заново.',
      exchange: 'Spotify не выдал доступ: '
    },
    en: {
      setupTitle: 'connect your phone',
      setup1: 'Open the Spotify developer dashboard and create an app with “Web API” ticked:',
      setup2: 'Paste this address into Redirect URI and save:',
      setup3: 'Copy the Client ID from the app settings and paste it below. The Client Secret is not needed.',
      copy: 'copy', copied: 'copied', signIn: 'sign in to Spotify', waitTitle: 'getting access…',
      doneTitle: 'point your phone camera here', doneText: 'On the phone: Kvarta → “scan code”. Do not show this code to anyone: it opens access to your Spotify.',
      wifi: 'Cannot scan? Send over Wi‑Fi',
      wifiText: 'The computer and the phone must be on the same network. Choose “send over Wi‑Fi” on the phone and type what it shows.',
      address: 'Phone address', code: 'Code on the phone screen', sendButton: 'send', sending: 'Sending…',
      ok: 'Done: the phone has accepted the sign-in. You can close this page.',
      wrong: 'The phone did not accept the code. Check it and try again.',
      unreachable: 'The phone does not answer. Check the address and that both are on the same Wi‑Fi.',
      badAddress: 'The address should look like 192.168.1.23',
      failedTitle: 'that did not work', again: 'start again',
      badClient: 'A Client ID has 32 characters: digits and letters a to f.',
      denied: 'The sign-in was cancelled on the Spotify page.',
      badState: 'The answer does not belong to this request. Start again.',
      exchange: 'Spotify did not grant access: '
    }
  };
  var language = (navigator.language || 'en').slice(0, 2) === 'ru' ? 'ru' : 'en';
  var t = texts[language];
  var redirect = location.origin + '/callback';
  var iterations = 50000; // The same number as in PairingBox.cs
  var scopes = [
    'user-read-playback-state', 'user-modify-playback-state', 'user-read-recently-played',
    'user-library-read', 'user-library-modify', 'user-follow-read', 'user-follow-modify',
    'playlist-read-private', 'playlist-read-collaborative', 'playlist-modify-public'
  ].join(' ');
  var payload = null; // Lives only in this page and is never written to disk.

  function $(id) { return document.getElementById(id); }

  function show(id) {
    ['setup', 'wait', 'done', 'failed'].forEach(function (name) { $(name).hidden = name !== id; });
  }

  function fail(text) { $('failedText').textContent = text; show('failed'); }

  function base64(bytes) { return btoa(String.fromCharCode.apply(null, new Uint8Array(bytes))); }

  function base64Url(bytes) {
    return base64(bytes).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  }

  function random(length) { return crypto.getRandomValues(new Uint8Array(length)); }

  async function signIn(clientId) {
    var verifier = base64Url(random(64));
    var state = base64Url(random(16));
    var challenge = base64Url(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier)));
    localStorage.setItem('client', clientId);
    sessionStorage.setItem('request', JSON.stringify({ clientId: clientId, verifier: verifier, state: state }));
    location.href = 'https://accounts.spotify.com/authorize?' + new URLSearchParams({
      client_id: clientId, response_type: 'code', redirect_uri: redirect, scope: scopes,
      state: state, code_challenge_method: 'S256', code_challenge: challenge
    });
  }

  async function finish(query) {
    var request = JSON.parse(sessionStorage.getItem('request') || 'null');
    sessionStorage.removeItem('request');
    history.replaceState(null, '', '/');
    if (!request || query.get('state') !== request.state) return fail(t.badState);
    if (query.get('error')) return fail(t.denied);
    show('wait');
    try {
      var response = await fetch('https://accounts.spotify.com/api/token', {
        method: 'POST',
        body: new URLSearchParams({
          grant_type: 'authorization_code', code: query.get('code'), redirect_uri: redirect,
          client_id: request.clientId, code_verifier: request.verifier
        })
      });
      var answer = await response.json();
      if (!response.ok || !answer.refresh_token) {
        return fail(t.exchange + (answer.error_description || answer.error || response.status));
      }
      payload = ['kvarta1', request.clientId, answer.refresh_token, Math.floor(Date.now() / 1000)].join('|');
      drawCode(payload);
      show('done');
    } catch (error) {
      fail(t.exchange + error.message);
    }
  }

  function drawCode(text) {
    var code = qrcode(0, 'L');
    code.addData(text);
    code.make();
    $('qr').innerHTML = code.createSvgTag({ cellSize: 4, margin: 16, scalable: true });
  }

  async function seal(text, code) {
    var salt = random(16);
    var iv = random(12);
    var encoder = new TextEncoder();
    var secret = await crypto.subtle.importKey('raw', encoder.encode(code), 'PBKDF2', false, ['deriveKey']);
    var key = await crypto.subtle.deriveKey(
      { name: 'PBKDF2', hash: 'SHA-256', salt: salt, iterations: iterations },
      secret, { name: 'AES-GCM', length: 256 }, false, ['encrypt']);
    var data = await crypto.subtle.encrypt({ name: 'AES-GCM', iv: iv }, key, encoder.encode(text));
    return JSON.stringify({ salt: base64(salt), iv: base64(iv), data: base64(data) });
  }

  $('login').addEventListener('submit', function (event) {
    event.preventDefault();
    var clientId = $('client').value.trim().toLowerCase();
    if (!/^[0-9a-f]{32}$/.test(clientId)) { $('setupError').textContent = t.badClient; return; }
    signIn(clientId);
  });

  $('send').addEventListener('submit', async function (event) {
    event.preventDefault();
    var result = $('sendResult');
    var button = this.querySelector('button');
    var address = $('address').value.trim();
    if (!/^\d{1,3}(\.\d{1,3}){3}$/.test(address)) { result.textContent = t.badAddress; return; }
    var code = $('code').value.toUpperCase().replace(/[^A-Z0-9]/g, '');
    result.textContent = t.sending;
    button.disabled = true;
    try {
      var response = await fetch('/send', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ address: address, message: await seal(payload, code) })
      });
      var answer = response.ok ? await response.text() : 'unreachable';
      result.textContent = t[answer] || t.unreachable;
    } catch (error) {
      result.textContent = t.unreachable;
    }
    button.disabled = false;
  });

  $('copy').addEventListener('click', function () {
    navigator.clipboard.writeText(redirect).then(function () { $('copy').textContent = t.copied; });
  });
  $('again').addEventListener('click', function () { show('setup'); });

  document.documentElement.lang = language;
  document.querySelectorAll('[data-t]').forEach(function (node) { node.textContent = t[node.dataset.t]; });
  $('redirect').textContent = redirect;
  $('client').value = localStorage.getItem('client') || '';
  if (location.pathname === '/callback') finish(new URLSearchParams(location.search));
  else show('setup');
})();
