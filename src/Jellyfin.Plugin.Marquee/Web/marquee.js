/* Marquee display. Vanilla JS, no framework, written for old tablets and TV browsers (ES5 + a little DOM). */
(function () {
  'use strict';

  // ---------------------------------------------------------------- settings

  var cfg = {};
  try { cfg = JSON.parse(document.getElementById('marquee-config').textContent) || {}; } catch (e) { cfg = {}; }

  var params = parseQuery(location.search);
  var apiQuery = buildQuery({ user: params.user, device: params.device, key: params.key });
  var forcedMode = params.mode === 'landscape' || params.mode === 'lobby' ? params.mode : null;
  var rotate = params.rotate === '90' ? 90 : params.rotate === '270' ? 270 : 0;
  var showLobbyInfo = cfg.lobbyInfoBoard !== false && params.info !== 'off' && params.info !== '0';
  var reducedMotion = !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);

  var HEADERS = { playing: 'NOW SHOWING', paused: 'NOW PAUSED', intermission: 'INTERMISSION', error: 'OUT OF ORDER' };
  var ERROR_AFTER_MS = 60000;
  var POLL_MS = 5000;
  var COMING_SOON_MS = 20000;

  // ---------------------------------------------------------------- elements

  var $ = function (sel, root) { return (root || document).querySelector(sel); };
  var stage = $('#stage');
  var drift = $('#drift');
  var plate = $('#plate');
  var plateBulbs = $('.plate-bulbs');
  var headerSpans = [$('.ht-a'), $('.ht-b')];
  var frame = $('#frame');
  var rail = $('.rail');
  var frameBulbs = $('.frame-bulbs');
  var frameInner = $('#frameInner');
  var posterWindow = $('#posterWindow');
  var posters = [$('.poster.p-a'), $('.poster.p-b')];
  var backdrops = stage.querySelectorAll('.backdrop img');
  var progressBar = $('.progress-bar');
  var info = $('#info');
  var el = {
    title: $('.title', info),
    titleText: $('.title-text', info),
    titleArt: $('.title-art', info),
    year: $('.year', info),
    episode: $('.l-episode', info),
    eptitle: $('.l-eptitle', info),
    chips: $('.chips', info),
    epname: $('.l-epname', info),
    score: $('.l-score', info),
    who: $('.who', info),
    where: $('.where', info)
  };

  // ---------------------------------------------------------------- state

  var geo = { mode: 'landscape', compact: false, u: 1, iu: 1 };
  var current = null;          // the last state from the server that is on screen
  var visualState = 'connecting';
  var headerIdx = 0;
  var headerText = '';
  var posterIdx = 0;
  var posterWanted = null;     // the poster URL we last asked for (relative, without size)
  var backdropIdx = 0;
  var backdropWanted = null;
  var lastOkAt = Date.now();
  var connectedAt = 0;
  var stopTimer = null, flashTimer = null, swapTimer = null, riseTimer = null, comingTimer = null, dimTimer = null;
  var comingList = null, comingIdx = 0;

  // Legacy iPad mode: iPads whose Safari is too old for flexbox gap (before 14.1, such as an iPad Air on iOS 12), or
  // ?legacyipad in the address (?legacyipad=off turns it off). Every other browser gets the normal page.
  var flexGap = hasFlexGap();
  if (!flexGap) { stage.classList.add('no-flex-gap'); }
  var legacyIpad = params.legacyipad != null ? !/^(off|0|false|no)$/i.test(params.legacyipad)
    : /iPad/.test(navigator.userAgent) && !flexGap;
  if (legacyIpad) { document.documentElement.classList.add('legacy-ipad'); }
  // A tablet has no overscan, so no safe-area inset. As a Home Screen app the status bar lies over the page.
  var homeScreenApp = navigator.standalone === true;
  var safeInset = !!cfg.safeAreaInset && !legacyIpad;
  var STATUS_BAR = legacyIpad && homeScreenApp && !rotate ? 20 : 0;

  applyColors(cfg.colors || {});
  stage.style.setProperty('--step', clamp(+cfg.bulbSpeedMs || 120, 60, 300) + 'ms');
  if (cfg.bulbsOff) { stage.classList.add('bulbs-off'); }
  if (cfg.showProgress) { stage.classList.add('show-progress'); }

  // ---------------------------------------------------------------- helpers

  function parseQuery(search) {
    var out = {};
    (search || '').replace(/^\?/, '').split('&').forEach(function (pair) {
      if (!pair) { return; }
      var i = pair.indexOf('=');
      var k = decodeURIComponent((i < 0 ? pair : pair.slice(0, i)).replace(/\+/g, ' '));
      var v = i < 0 ? '' : decodeURIComponent(pair.slice(i + 1).replace(/\+/g, ' '));
      out[k] = v;
    });
    return out;
  }

  function buildQuery(obj) {
    var parts = [];
    for (var k in obj) {
      if (Object.prototype.hasOwnProperty.call(obj, k) && obj[k]) { parts.push(encodeURIComponent(k) + '=' + encodeURIComponent(obj[k])); }
    }
    return parts.length ? '?' + parts.join('&') : '';
  }

  function withParams(url, extra) {
    var parts = [];
    for (var k in extra) {
      if (Object.prototype.hasOwnProperty.call(extra, k) && extra[k] != null && extra[k] !== '') { parts.push(encodeURIComponent(k) + '=' + encodeURIComponent(extra[k])); }
    }
    if (!parts.length) { return url; }
    return url + (url.indexOf('?') < 0 ? '?' : '&') + parts.join('&');
  }

  function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }

  function px(n) { return Math.round(n * 100) / 100 + 'px'; }

  function place(node, left, top, width, height) {
    node.style.left = px(left);
    node.style.top = px(top);
    node.style.width = px(width);
    node.style.height = px(height);
  }

  function getJSON(url, ok, fail) {
    var xhr = new XMLHttpRequest();
    xhr.open('GET', url, true);
    xhr.timeout = 10000;
    xhr.onload = function () {
      if (xhr.status >= 200 && xhr.status < 300) {
        var data = null;
        try { data = JSON.parse(xhr.responseText); } catch (e) { if (fail) { fail(); } return; }
        ok(data);
      } else if (fail) { fail(); }
    };
    xhr.onerror = xhr.ontimeout = function () { if (fail) { fail(); } };
    xhr.send();
  }

  function restart(node, cls) {
    node.classList.remove(cls);
    void node.offsetWidth; // restart the CSS animation
    node.classList.add(cls);
  }

  function fmtMinutes(m) {
    if (m < 60) { return m + ' min'; }
    var h = Math.floor(m / 60), r = m % 60;
    return r ? h + ' h ' + r + ' min' : h + ' h';
  }

  // ---------------------------------------------------------------- colours

  function hexToRgb(hex) {
    var m = /^#?([0-9a-f]{6})$/i.exec(hex || '');
    if (!m) { return null; }
    var n = parseInt(m[1], 16);
    return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  }

  // Mixes a colour towards white (t > 0) or black (t < 0).
  function shade(rgb, t) {
    var target = t > 0 ? 255 : 0, a = Math.abs(t);
    var out = rgb.map(function (c) { return Math.round(c + (target - c) * a); });
    return '#' + out.map(function (c) { return (c < 16 ? '0' : '') + c.toString(16); }).join('');
  }

  // The settings page sends one colour per part; bevels, pleats and sockets are derived from it. A colour equal to
  // the design default leaves the stylesheet's hand-picked shades alone.
  function applyColors(colors) {
    var COLOR_DEFAULTS = {
      background: '#5A0F14', backgroundEdge: '#0E0A0A', plate: '#8E1B1F', plateText: '#D4A437', trim: '#D4A437',
      rail: '#2C1414', bulbOn: '#FFF3C4', bulbGlow: '#FFB547', bulbOff: '#4A3A26', curtain: '#8E1B1F',
      title: '#D4A437', text: '#F4EAD5', muted: '#B9A98A'
    };
    var root = document.documentElement.style;
    function set(name, value) { root.setProperty(name, value); }
    Object.keys(COLOR_DEFAULTS).forEach(function (key) {
      var hex = colors[key];
      var rgb = hexToRgb(hex);
      if (!rgb || hex.toUpperCase() === COLOR_DEFAULTS[key]) { return; }
      switch (key) {
        case 'background':
          set('--velvet-red', hex); set('--bg-mid', shade(rgb, -0.43));
          set('--inner-hi', shade(rgb, -0.18)); set('--inner-mid', shade(rgb, -0.62));
          break;
        case 'backgroundEdge': set('--velvet-black', hex); break;
        case 'plate':
          set('--marquee-red', hex); set('--plate-hi', shade(rgb, 0.14)); set('--plate-lo', shade(rgb, -0.26));
          set('--plate-rgb', rgb.join(', '));
          set('--ph-1', shade(rgb, -0.14)); set('--ph-2', shade(rgb, -0.57)); set('--ph-3', shade(rgb, -0.8));
          break;
        case 'plateText': set('--plate-text', hex); break;
        case 'trim': set('--gold-mid', hex); set('--gold-hi', shade(rgb, 0.5)); set('--gold-lo', shade(rgb, -0.35)); break;
        case 'rail': set('--rail-hi', hex); set('--rail-lo', shade(rgb, -0.48)); break;
        case 'bulbOn': set('--bulb-on', hex); break;
        case 'bulbGlow': set('--bulb-glow', hex); set('--bulb-glow-a', 'rgba(' + rgb.join(', ') + ', 0.75)'); break;
        case 'bulbOff': set('--bulb-off', hex); set('--bulb-off-hi', shade(rgb, 0.2)); set('--bulb-off-lo', shade(rgb, -0.48)); break;
        case 'curtain':
          set('--curtain-1', shade(rgb, -0.48)); set('--curtain-2', hex); set('--curtain-3', shade(rgb, 0.15));
          set('--curtain-4', shade(rgb, -0.25)); set('--curtain-5', shade(rgb, -0.58)); set('--curtain-bg', shade(rgb, -0.82));
          set('--valance-hi', shade(rgb, 0.12)); set('--valance-lo', shade(rgb, -0.22));
          break;
        case 'title': set('--title', hex); break;
        case 'text': set('--ivory', hex); break;
        case 'muted': set('--muted', hex); break;
      }
    });
  }

  // ---------------------------------------------------------------- layout

  function layout() {
    var vw = window.innerWidth, vh = window.innerHeight;
    var W = rotate ? vh : vw, H = rotate ? vw : vh;
    var top = STATUS_BAR;
    stage.style.width = W + 'px';
    stage.style.height = H + 'px';
    stage.style.transform = rotate === 90 ? 'translate(' + vw + 'px,0) rotate(90deg)'
      : rotate === 270 ? 'translate(0,' + vh + 'px) rotate(-90deg)' : '';

    var mode = forcedMode || cfg.defaultLayout;
    if (mode !== 'landscape' && mode !== 'lobby') { mode = (H > W || W < 768) ? 'lobby' : 'landscape'; }
    geo.mode = mode;
    geo.compact = mode === 'lobby' && W < 768;
    stage.classList.toggle('lobby', mode === 'lobby');
    stage.classList.toggle('landscape', mode === 'landscape');
    stage.classList.toggle('compact', geo.compact);
    stage.classList.toggle('no-info', mode === 'lobby' && !showLobbyInfo);

    drift.style.top = px(top);
    H -= top;
    if (mode === 'lobby') { layoutLobby(W, H); } else { layoutLandscape(W, H); }
    fitHeader();
    fitTitle();
  }

  // The info text's own scale. In legacy iPad mode it grows into the spare space of the 4:3 screen, where the 16:9
  // scale is too small to read from across a room; everywhere else it is the page scale.
  function setInfoScale(iu) {
    geo.iu = iu;
    info.style.setProperty('--u', iu + 'px');
  }

  function setFrameVars(u, t1, railW, t2, bulb) {
    geo.u = u;
    stage.style.setProperty('--u', u + 'px');
    stage.style.setProperty('--t1', px(t1));
    stage.style.setProperty('--rail', px(railW));
    stage.style.setProperty('--t2', px(t2));
    stage.style.setProperty('--bulb', px(bulb));
  }

  // Landscape: header plate across the top; framed poster left; info right, vertically centred.
  function layoutLandscape(W, H) {
    var u = Math.min(W / 1920, H / 1080);
    var t1 = 18 * u, railW = 44 * u, t2 = 4 * u, F = t1 + railW + t2;
    setFrameVars(u, t1, railW, t2, 22 * u);
    setInfoScale(legacyIpad ? clamp(H / 1080, u, 1.3 * u) : u);

    var short = Math.min(W, H);
    var mx = safeInset ? W * 0.05 : short * 0.04;
    var my = safeInset ? H * 0.05 : short * 0.04;
    var cw = W - 2 * mx, ch = H - 2 * my;
    var plateH = 132 * u, gap = 28 * u, infoGap = 64 * u;

    var ph = ch - plateH - gap - 2 * F;
    var pw = ph * 2 / 3;
    var infoW = Math.min(820 * u, cw - (pw + 2 * F) - infoGap);
    var minInfo = cw * 0.38;
    if (infoW < minInfo) {
      infoW = Math.min(820 * u, minInfo);
      pw = cw - infoW - infoGap - 2 * F;
      ph = pw * 1.5;
    }

    var frameW = pw + 2 * F, frameH = ph + 2 * F;
    var groupW = frameW + infoGap + infoW;
    var gx = mx + (cw - groupW) / 2;
    var fy = my + plateH + gap + Math.max(0, (ch - plateH - gap - frameH) / 2);

    if (plate.parentNode !== drift) { drift.insertBefore(plate, frame); }
    if (info.parentNode !== drift) { drift.appendChild(info); }
    place(plate, gx, fy - gap - plateH, groupW, plateH);
    place(frame, gx, fy, frameW, frameH);
    place(info, gx + frameW + infoGap, fy, infoW, frameH);
    posterWindow.style.left = posterWindow.style.top = '';
    posterWindow.style.width = posterWindow.style.height = '';

    buildFrameBulbs(frameW - 2 * t1, frameH - 2 * t1, railW, 44 * u);
    buildPlateBulbs(groupW - 12 * u, 22 * u, 44 * u, 20 * u);
  }

  // Lobby: the bulb frame on the screen edge; header, poster and info board stacked inside it.
  function layoutLobby(W, H) {
    var inset = safeInset ? 0.05 : 0;
    var cx = W * inset, cy = H * inset, cw = W - 2 * cx, ch = H - 2 * cy;
    var u = Math.min(cw / 1080, ch / 1920);
    var t1 = 24 * u, railW = 56 * u, t2 = 8 * u, F = t1 + railW + t2;
    setFrameVars(u, t1, railW, t2, 28 * u);

    var innerW = cw - 2 * F, innerH = ch - 2 * F;
    var plateH = geo.compact ? Math.max(90 * u, 64) : 140 * u;
    // 904: the design board's width (1080 less the frame).
    setInfoScale(legacyIpad && !geo.compact ? clamp(innerW / 904, u, 1.35 * u) : u);
    var infoH = showLobbyInfo ? (geo.compact ? Math.max(240 * u, 120) : 240 * geo.iu) : 0;
    var availH = innerH - plateH - infoH;
    var pw = innerW, ph = pw * 1.5;
    if (ph > availH) { ph = availH; pw = ph / 1.5; }

    place(frame, cx, cy, cw, ch);
    if (plate.parentNode !== frameInner) { frameInner.insertBefore(plate, posterWindow); }
    if (info.parentNode !== frameInner) { frameInner.appendChild(info); }
    place(plate, 0, 0, innerW, plateH);
    place(posterWindow, (innerW - pw) / 2, plateH + (availH - ph) / 2, pw, ph);
    place(info, 0, innerH - infoH, innerW, infoH);

    buildFrameBulbs(cw - 2 * t1, ch - 2 * t1, railW, 56 * u);
    plateBulbs.innerHTML = '';
  }

  // Bulbs on the centre line of the rail, corners always lit, under 120 in all.
  function buildFrameBulbs(w, h, railW, spacing) {
    var x0 = railW / 2, y0 = railW / 2, x1 = w - railW / 2, y1 = h - railW / 2;
    var pw = x1 - x0, ph = y1 - y0;
    var nx = Math.max(2, Math.round(pw / spacing)), ny = Math.max(2, Math.round(ph / spacing));
    while (2 * (nx + ny) > 120 && (nx > 2 || ny > 2)) {
      nx = Math.max(2, Math.floor(nx * 0.9));
      ny = Math.max(2, Math.floor(ny * 0.9));
    }
    var pts = [], i;
    for (i = 0; i < nx; i++) { pts.push([x0 + pw * i / nx, y0, i === 0]); }
    for (i = 0; i < ny; i++) { pts.push([x1, y0 + ph * i / ny, i === 0]); }
    for (i = 0; i < nx; i++) { pts.push([x1 - pw * i / nx, y1, i === 0]); }
    for (i = 0; i < ny; i++) { pts.push([x0, y1 - ph * i / ny, i === 0]); }
    renderBulbs(frameBulbs, pts);
  }

  function buildPlateBulbs(w, y, spacing, edge) {
    var n = Math.max(2, Math.round((w - 2 * edge) / spacing) + 1);
    var pts = [];
    for (var i = 0; i < n; i++) { pts.push([edge + (w - 2 * edge) * i / (n - 1), y, false]); }
    renderBulbs(plateBulbs, pts);
  }

  function renderBulbs(container, pts) {
    var html = '';
    var n = pts.length;
    for (var i = 0; i < n; i++) {
      var k = (3 - (i % 3)) % 3;   // clockwise chase phase
      var r = i % 3;               // reverse chase phase
      html += '<i class="bulb' + (pts[i][2] ? ' corner' : '') + '" style="left:' + px(pts[i][0]) + ';top:' + px(pts[i][1]) +
        ';--k:' + k + ';--r:' + r + ';--w:' + (i / n).toFixed(3) + '"></i>';
    }
    container.innerHTML = html;
  }

  function fitHeader() {
    headerSpans.forEach(function (span) { span.style.fontSize = ''; });
    var h1 = headerSpans[0].parentNode;
    h1.style.fontSize = '';
    var max = plate.clientWidth * 0.9;
    var width = Math.max(headerSpans[0].scrollWidth, headerSpans[1].scrollWidth);
    if (max > 0 && width > max) {
      var size = parseFloat(window.getComputedStyle(h1).fontSize);
      h1.style.fontSize = Math.floor(size * max / width) + 'px';
    }
  }

  // Lobby titles stay on one line: 64 px, then 48 px, then an ellipsis.
  var BOARD_TITLE_SIZES = [64, 58, 52, 46, 40, 34];

  function fitTitle() {
    el.title.classList.remove('shrink');
    el.title.style.fontSize = '';
    if (info.classList.contains('art-board')) {
      // A text title in the board wraps onto as many lines as fit, at the largest size that fits.
      if (!el.title.classList.contains('has-art') && el.title.clientHeight) {
        for (var i = 0; i < BOARD_TITLE_SIZES.length; i++) {
          el.title.style.fontSize = BOARD_TITLE_SIZES[i] * geo.iu + 'px';
          if (el.title.scrollHeight <= el.title.clientHeight + 1 && el.title.scrollWidth <= el.title.clientWidth + 1) { break; }
        }
      }
      fitTitleArt();
      fitChips();
      return;
    }
    if (geo.mode === 'lobby' && el.title.scrollWidth > el.title.clientWidth + 1) { el.title.classList.add('shrink'); }
    fitTitleArt();
    fitChips();
  }

  // A clear logo gets whatever height the info panel has left after the other lines, so a tall, stacked logo can
  // never spill over the poster.
  function fitTitleArt() {
    var art = el.titleArt;
    art.style.maxHeight = '';
    if (art.hidden || !info.clientHeight || info.classList.contains('art-board')) { return; }
    var preferred = art.getBoundingClientRect().height;
    var others = info.scrollHeight - preferred;
    var room = info.clientHeight - others - 8 * geo.iu;
    if (room < preferred) { art.style.maxHeight = Math.max(48 * geo.iu, room) + 'px'; }
  }

  var failedArt = {};

  // ---------------------------------------------------------------- header, bulbs

  function setVisualState(name) {
    visualState = name;
    var cls = stage.className.split(/\s+/).filter(function (c) { return c && c.indexOf('s-') !== 0; });
    cls.push('s-' + name);
    stage.className = cls.join(' ');
  }

  function setHeader(text) {
    if (text === headerText) { return; }
    headerText = text;
    var next = headerSpans[1 - headerIdx], prev = headerSpans[headerIdx];
    next.textContent = text;
    next.classList.remove('off');
    next.removeAttribute('aria-hidden');
    prev.classList.add('off');
    prev.setAttribute('aria-hidden', 'true');
    headerIdx = 1 - headerIdx;
    fitHeader();
  }

  function flashBulbs() {
    if (reducedMotion) { return; }
    clearTimeout(flashTimer);
    restart(stage, 'flash');
    flashTimer = setTimeout(function () { stage.classList.remove('flash'); }, 700);
  }

  // ---------------------------------------------------------------- poster, backdrop

  function setVisual(kind) {
    stage.classList.toggle('v-poster', kind === 'poster' || kind === 'coming');
    stage.classList.toggle('v-placeholder', kind === 'placeholder');
    stage.classList.toggle('v-curtain', kind === 'curtain');
    stage.classList.toggle('v-coming', kind === 'coming');
  }

  function posterHeight() {
    var h = (posterWindow.clientHeight || 1080) * (window.devicePixelRatio || 1);
    return clamp(Math.ceil(h / 120) * 120, 240, 2160);
  }

  // Cross-fades to a new poster once it has loaded; null shows the gold placeholder card.
  function setPoster(url, alt, visualWhenShown) {
    var kind = visualWhenShown || 'poster';
    if (url === posterWanted) {
      if (url) { posters[posterIdx].alt = alt; setVisual(kind); }
      else { setVisual(kind === 'curtain' ? 'curtain' : 'placeholder'); }
      return;
    }
    posterWanted = url;
    if (!url) {
      posters[0].classList.remove('on');
      posters[1].classList.remove('on');
      setVisual(kind === 'curtain' ? 'curtain' : 'placeholder');
      return;
    }
    var next = posters[1 - posterIdx];
    var src = withParams(url, { h: posterHeight(), key: params.key });
    next.onload = function () {
      if (posterWanted !== url) { return; }
      next.alt = alt;
      next.classList.add('on');
      posters[posterIdx].classList.remove('on');
      posterIdx = 1 - posterIdx;
      setVisual(kind);
    };
    next.onerror = function () {
      if (posterWanted !== url) { return; }
      posters[0].classList.remove('on');
      posters[1].classList.remove('on');
      setVisual('placeholder');
    };
    next.src = src;
  }

  function setBackdrop(url) {
    if (!cfg.blurredBackdrop) { url = null; }
    if (url === backdropWanted) { return; }
    backdropWanted = url;
    if (!url) {
      backdrops[0].classList.remove('on');
      backdrops[1].classList.remove('on');
      return;
    }
    var next = backdrops[1 - backdropIdx];
    next.onload = function () {
      if (backdropWanted !== url) { return; }
      next.classList.add('on');
      backdrops[backdropIdx].classList.remove('on');
      backdropIdx = 1 - backdropIdx;
    };
    next.src = withParams(url, { key: params.key });
  }

  function setProgress(p) {
    progressBar.style.transform = 'scaleX(' + (p == null ? 0 : clamp(p, 0, 1)) + ')';
  }

  // ---------------------------------------------------------------- info panel

  function scoreBand(score) { return score >= 7 ? 'good' : score >= 5 ? 'mid' : 'bad'; }

  function episodeParts(s) {
    var range = s.episodeEnd != null && s.episodeEnd !== s.episode;
    // Jellyfin's own style: S1:E2, S1:E5–E6, specials S0:E1.
    var shortSeason = s.season != null ? 'S' + s.season : '';
    var shortEp = s.episode == null ? '' : 'E' + s.episode + (range ? '–E' + s.episodeEnd : '');
    var shortCode = [shortSeason, shortEp].filter(Boolean).join(':');
    return {
      short: shortCode
    };
  }

  function chipsFor(s) {
    var chips = [];
    if (s.runtimeMinutes) {
      if (cfg.runtimeShowsRemaining && s.positionMinutes != null) {
        chips.push({ text: fmtMinutes(Math.max(0, s.runtimeMinutes - s.positionMinutes)) + ' left' });
      } else {
        chips.push({ text: fmtMinutes(s.runtimeMinutes) });
      }
    }
    if (typeof s.tmdbScore === 'number' && s.tmdbScore > 0) {
      chips.push({ text: 'TMDB ' + s.tmdbScore.toFixed(1), cls: 'score ' + scoreBand(s.tmdbScore) });
    }
    return chips;
  }

  // What each line says, for the current layout.
  function infoModel(s) {
    var m = { title: '', titleArt: null, year: '', episode: '', eptitle: '', chips: [], epChips: [], score: null, person: null, place: null, lobbyMeta: false, artBoard: false };
    var lobby = geo.mode === 'lobby';
    if (s.state === 'playing' || s.state === 'paused') {
      m.title = s.title || '';
      m.titleArt = s.titleArtUrl || null;
      m.year = s.year ? '(' + s.year + ')' : '';
      m.chips = chipsFor(s);
      m.person = s.user ? { name: s.user, image: s.userImageUrl || null, showName: s.showUserName !== false } : null;
      m.place = placeFor(s);
      // Lobby with a clear logo: logo centred, server bottom-left, score and runtime on the right (see marquee.css).
      // Lobby board (clear logo, clear art or the title as text): see marquee.css.
      if (m.titleArt && failedArt[m.titleArt]) { m.titleArt = null; }
      m.artBoard = lobby && !geo.compact;
      if (s.type === 'Episode') {
        var ep = episodeParts(s);
        // The S1:E2 code and the episode name are boxes like the runtime chip. Landscape: ahead of the runtime.
        // Lobby: the name sits alone on the bottom row; logo board: code and name centred on the bottom row.
        var code = ep.short ? { text: ep.short } : null;
        var name = s.episodeTitle ? { text: s.episodeTitle, cls: 'name' } : null;
        if (m.artBoard) {
          m.epChips = [code, name].filter(Boolean);
        } else if (lobby) {
          if (name) { m.epChips = [name]; }
          if (code) { m.chips.unshift(code); }
        } else {
          m.chips = [code, name].filter(Boolean).concat(m.chips);
        }
      }
      // Logo board: the score sits at the far right of the logo row; the runtime at the far right of the bottom row.
      if (m.artBoard) {
        m.score = m.chips.filter(function (c) { return /score/.test(c.cls || ''); })[0] || null;
        m.chips = m.chips.filter(function (c) { return c !== m.score; });
      }
      m.lobbyMeta = lobby;
      if (lobby && geo.compact && m.episode) { m.chips.unshift({ text: m.episode, plain: true }); m.episode = ''; }
    } else if (s.state === 'intermission') {
      var item = s.comingSoon && s.comingSoon.length ? s.comingSoon[comingIdx % s.comingSoon.length] : null;
      if (item) {
        m.title = item.title;
        m.year = item.year ? '(' + item.year + ')' : '';
        m.episode = 'Recently added';
      } else {
        m.eptitle = 'The next feature will begin shortly.';
        if (lobby) { m.episode = m.eptitle; m.eptitle = ''; }
      }
      m.place = placeFor(s);
      m.lobbyMeta = lobby;
    } else if (s.state === 'error') {
      m.eptitle = 'We are experiencing technical difficulties.';
      if (lobby) { m.episode = m.eptitle; m.eptitle = ''; }
    }
    return m;
  }

  function placeFor(s) {
    if (!s.server && !s.serverLogoUrl) { return null; }
    return { name: s.server || '', logo: s.serverLogoUrl || null };
  }

  // Clear logo / clear art replaces the title text once it has loaded; the text stays for screen readers and comes
  // back if the image fails.
  function fillTop(m) {
    info.classList.toggle('art-board', !!m.artBoard);
    // Nothing under the title (movies, other videos): it gets the whole centre column.
    info.classList.toggle('no-ep', !!m.artBoard && !m.epChips.length);
    el.titleText.textContent = m.title;
    el.year.textContent = m.year;
    el.title.style.display = m.title ? '' : 'none';
    var art = el.titleArt;
    if (!m.titleArt) {
      art.hidden = true;
      art.removeAttribute('src');
      el.title.classList.remove('has-art');
      return;
    }
    var h = clamp(Math.ceil(240 * geo.iu * (window.devicePixelRatio || 1) / 60) * 60, 120, 1080);
    var src = withParams(m.titleArt, { h: h, key: params.key });
    if (art.getAttribute('src') === src) { return; }
    art.alt = m.title;
    art.onload = function () { art.hidden = false; el.title.classList.add('has-art'); fitTitle(); };
    art.onerror = function () {
      art.hidden = true;
      el.title.classList.remove('has-art');
      // Back to the text title (and, in lobby mode, the stacked board).
      failedArt[m.titleArt] = true;
      if (current) { renderInfo(current, 'none'); }
    };
    art.hidden = true;
    el.title.classList.remove('has-art');
    art.src = src;
  }

  // Words get their own element so the flex gap spaces them from pictures and other words.
  function textSpan(text) {
    var t = document.createElement('span');
    t.textContent = text;
    return t;
  }

  function img(cls, src, alt) {
    var i = document.createElement('img');
    i.className = cls;
    i.alt = alt;
    i.decoding = 'async';
    i.src = withParams(src, { key: params.key });
    return i;
  }

  // "Watching: [picture] Alex": the picture, the name, or both, as the settings say.
  function personNode(person, label, cls) {
    var span = document.createElement('span');
    span.className = cls || (label ? 'who' : 'chip-person');
    if (label) { span.appendChild(textSpan(label)); }
    var named = person.showName || !person.image;
    if (person.image) {
      var pic = img('avatar', person.image, person.name);
      pic.onerror = function () {
        if (pic.parentNode) { pic.parentNode.removeChild(pic); }
        if (!named) { span.appendChild(textSpan(person.name)); }
      };
      span.appendChild(pic);
    }
    if (named) { span.appendChild(textSpan(person.name)); }
    return span;
  }

  // "on Basement-Jellyfin", or the uploaded server logo in its place.
  function placeNode(place, label, cls) {
    var span = document.createElement('span');
    span.className = cls;
    if (label) { span.appendChild(textSpan(label)); }
    if (place.logo) {
      var logo = img('server-logo', place.logo, place.name || 'Server logo');
      logo.onerror = function () {
        if (logo.parentNode) { logo.parentNode.removeChild(logo); }
        span.appendChild(textSpan(place.name));
      };
      span.appendChild(logo);
    } else {
      span.appendChild(textSpan(place.name));
    }
    return span;
  }


  function chipNode(c) {
    var span = document.createElement('span');
    span.className = c.plain ? 'chip-text' : 'chip' + (c.cls ? ' ' + c.cls : '');
    if (c.cls === 'name') {
      // The text pans inside its box when it is too long for it (see fitChips).
      var inner = document.createElement('span');
      inner.className = 'pan-text';
      inner.textContent = c.text;
      span.appendChild(inner);
    } else {
      span.textContent = c.text;
    }
    return span;
  }

  // An episode name too long for its box pans slowly to its end and back, with a rest at each end.
  function fitChips() {
    var boxes = info.querySelectorAll('.chip.name');
    for (var i = 0; i < boxes.length; i++) {
      var box = boxes[i];
      var text = box.firstChild;
      box.classList.remove('pan');
      var style = getComputedStyle(box);
      var room = box.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
      var over = text.scrollWidth - room;
      if (over > 1) {
        box.style.setProperty('--pan', -Math.ceil(over) + 'px');
        box.style.setProperty('--pan-time', Math.max(6, over / (40 * geo.iu) + 4).toFixed(1) + 's');
        box.classList.add('pan');
      }
    }
    // The logo keeps clear of the score on both sides so it stays centred.
    info.style.setProperty('--score-w', el.score.offsetWidth ? el.score.offsetWidth + 'px' : '0px');
  }

  function fillRest(m) {
    el.episode.textContent = m.episode;
    el.eptitle.textContent = m.eptitle;
    el.chips.innerHTML = '';
    m.chips.forEach(function (c) { el.chips.appendChild(chipNode(c)); });
    el.epname.innerHTML = '';
    m.epChips.forEach(function (c) { el.epname.appendChild(chipNode(c)); });
    el.score.innerHTML = '';
    if (m.score) { el.score.appendChild(chipNode(m.score)); }
    var footer = $('.footer', info);
    footer.innerHTML = '';
    if (m.artBoard) {
      // Board: the server logo square in the bottom-left corner, the viewer small above it (picture, else name).
      if (m.place) { footer.appendChild(placeNode(m.place, '', 'who')); }
      if (m.person) {
        var viewer = personNode({ name: m.person.name, image: m.person.image, showName: !m.person.image }, '', 'board-user');
        footer.appendChild(viewer);
      }
      return;
    }
    // "[Alex] on [server]": in the footer (landscape), or at the end of the chip line (compact lobby).
    var target = m.lobbyMeta && !m.artBoard ? el.chips : footer;
    var cls = m.lobbyMeta && !m.artBoard ? 'chip-person' : 'who';
    if (m.person) { target.appendChild(personNode(m.person, '', cls)); }
    if (m.place) { target.appendChild(placeNode(m.place, m.person ? 'on' : '', cls)); }

  }

  // how: 'rise' (new title: lines rise 12 px and fade in, staggered 80 ms), 'swap' (next episode: only the
  // episode lines and chips cross-fade), or 'none' (a quiet update).
  function renderInfo(s, how) {
    var m = infoModel(s);
    clearTimeout(swapTimer);
    clearTimeout(riseTimer);
    if (how === 'swap') {
      info.classList.add('swap-out');
      swapTimer = setTimeout(function () {
        fillTop(m);
        fillRest(m);
        fitTitle();
        info.classList.remove('swap-out');
      }, 200);
      return;
    }
    info.classList.remove('swap-out');
    fillTop(m);
    fillRest(m);
    fitTitle();
    if (how === 'rise') {
      var lines = [el.title, el.episode, el.eptitle, el.chips, $('.footer', info), el.epname, el.score];
      var n = 0;
      lines.forEach(function (line) { if (line && line.textContent) { line.style.setProperty('--i', n++); } });
      restart(info, 'rise');
      riseTimer = setTimeout(function () { info.classList.remove('rise'); }, 1400);
    }
  }

  // ---------------------------------------------------------------- states

  function isLive(s) { return !!s && (s.state === 'playing' || s.state === 'paused'); }

  function apply(s) {
    if (!s || !s.state) { return; }
    var prev = current;
    current = s;
    clearTimeout(stopTimer);
    stage.classList.remove('fading');

    if (isLive(s)) {
      stopComingSoon();
      undim();
      setDrift(false);
      var alt = 'Poster for ' + (s.title || 'the feature');
      var wasLive = isLive(prev) && visualState !== 'error';
      var newItem = !wasLive || prev.itemKey !== s.itemKey;
      var sameSeries = wasLive && s.type === 'Episode' && prev.groupKey === s.groupKey;

      if (newItem && !sameSeries) {
        flashBulbs();
        setPoster(s.posterUrl || null, alt);
        renderInfo(s, 'rise');
      } else if (newItem) {
        setPoster(s.posterUrl || null, alt);
        renderInfo(s, 'swap');
      } else {
        setPoster(s.posterUrl || null, alt);
        renderInfo(s, 'none');
      }
      setBackdrop(s.backdropUrl || null);
      setProgress(s.progress);
      setVisualState(s.state);
      setHeader(HEADERS[s.state]);
      return;
    }

    if (s.state === 'intermission') {
      if (isLive(prev) && visualState !== 'error' && !reducedMotion) {
        // Bulbs chase in reverse once, the poster fades, then Intermission.
        setVisualState('stopping');
        stage.classList.add('fading');
        stopTimer = setTimeout(function () {
          stage.classList.remove('fading');
          showIntermission(s, true);
        }, 1500);
      } else {
        showIntermission(s, visualState !== 'intermission');
      }
    }
  }

  function showIntermission(s, entering) {
    setVisualState('intermission');
    setHeader(HEADERS.intermission);
    setBackdrop(null);
    setProgress(null);
    setDrift(true);
    if (entering) { scheduleDim(); }

    var list = s.comingSoon && s.comingSoon.length ? s.comingSoon : null;
    if (list) {
      var same = comingList && JSON.stringify(comingList) === JSON.stringify(list);
      comingList = list;
      if (!same || entering) { comingIdx = 0; showComingSoon(true); }
      if (!comingTimer) {
        comingTimer = setInterval(function () { comingIdx++; showComingSoon(true); }, COMING_SOON_MS);
      }
    } else {
      stopComingSoon();
      setPoster(null, '', 'curtain');
      renderInfo(s, entering ? 'rise' : 'none');
    }
  }

  function showComingSoon(animate) {
    if (!comingList || !current || current.state !== 'intermission') { return; }
    var item = comingList[comingIdx % comingList.length];
    setPoster(item.posterUrl, 'Poster for ' + item.title, 'coming');
    renderInfo(current, animate ? 'rise' : 'none');
  }

  function stopComingSoon() {
    clearInterval(comingTimer);
    comingTimer = null;
    comingList = null;
  }

  function showError() {
    if (visualState === 'error') { return; }
    clearTimeout(stopTimer);
    stopComingSoon();
    stage.classList.remove('fading');
    setVisualState('error');
    setHeader(HEADERS.error);
    setPoster(null, '');
    setBackdrop(null);
    setProgress(null);
    renderInfo({ state: 'error' }, 'none');
  }

  // ---------------------------------------------------------------- live updates

  var source = null;
  var pollTimer = null;
  var reconnectTimer = null;

  function markOk() {
    lastOkAt = Date.now();
    if (visualState === 'error' && current) { var s = current; current = null; apply(s); }
  }

  function setReconnecting(on) {
    stage.classList.toggle('reconnecting', on && Date.now() - connectedAt > 3000);
  }

  function connect() {
    clearTimeout(reconnectTimer);
    if (!window.EventSource) { startPolling(); return; }
    try {
      source = new EventSource('api/events' + apiQuery);
    } catch (e) {
      startPolling();
      return;
    }
    source.addEventListener('open', function () {
      connectedAt = Date.now();
      stopPolling();
      stage.classList.remove('reconnecting');
      markOk();
    });
    source.addEventListener('state', function (e) {
      var s = null;
      try { s = JSON.parse(e.data); } catch (err) { return; }
      markOk();
      apply(s);
    });
    source.addEventListener('heartbeat', markOk);
    source.addEventListener('config', function () { setTimeout(function () { location.reload(); }, 800); });
    source.addEventListener('error', function () {
      setReconnecting(true);
      startPolling();
      if (source && source.readyState === 2) {
        source.close();
        source = null;
        reconnectTimer = setTimeout(connect, 5000);
      }
    });
  }

  function poll() {
    getJSON('api/now-playing' + apiQuery, function (s) { markOk(); apply(s); });
  }

  function startPolling() {
    if (pollTimer) { return; }
    poll();
    pollTimer = setInterval(poll, POLL_MS);
  }

  function stopPolling() {
    clearInterval(pollTimer);
    pollTimer = null;
  }

  // Out of Order once Jellyfin has been unreachable for 60 s.
  setInterval(function () {
    var quiet = Date.now() - lastOkAt;
    if (quiet > 20000) { getJSON('api/health', markOk); }
    if (quiet > ERROR_AFTER_MS) { showError(); }
    if (source && source.readyState !== 1) { setReconnecting(true); }
  }, 5000);

  // ---------------------------------------------------------------- kiosk care

  // Keep the screen awake where the Wake Lock API exists.
  var wakeLock = null;
  function requestWake() {
    if (!navigator.wakeLock || document.visibilityState !== 'visible' || wakeLock) { return; }
    navigator.wakeLock.request('screen').then(function (lock) {
      wakeLock = lock;
      lock.addEventListener('release', function () { wakeLock = null; });
    })['catch'](function () { /* not allowed until a tap */ });
  }
  document.addEventListener('visibilitychange', requestWake);
  requestWake();

  // Fullscreen on first tap.
  function firstTap() {
    document.removeEventListener('click', firstTap);
    document.removeEventListener('touchend', firstTap);
    var root = document.documentElement;
    var req = root.requestFullscreen || root.webkitRequestFullscreen;
    if (req && !homeScreenApp && !(document.fullscreenElement || document.webkitFullscreenElement)) {
      try { var p = req.call(root); if (p && p['catch']) { p['catch'](function () {}); } } catch (e) { /* ignore */ }
    }
    requestWake();
  }
  document.addEventListener('click', firstTap);
  document.addEventListener('touchend', firstTap);

  // Hide the cursor after 3 s without movement.
  var cursorTimer = null;
  function showCursor() {
    document.body.classList.remove('hide-cursor');
    clearTimeout(cursorTimer);
    cursorTimer = setTimeout(function () { document.body.classList.add('hide-cursor'); }, 3000);
  }
  document.addEventListener('mousemove', showCursor);
  showCursor();

  // Reload once a day at 4 am local time to shed any memory creep.
  (function () {
    var now = new Date();
    var next = new Date(now.getFullYear(), now.getMonth(), now.getDate(), 4, 0, 0, 0);
    if (next <= now) { next.setDate(next.getDate() + 1); }
    // Only when Jellyfin answers: a wall tablet that reloads into an error page has no way back.
    function reloadWhenUp() {
      getJSON('api/health', function () { location.reload(); }, function () { setTimeout(reloadWhenUp, 300000); });
    }
    setTimeout(reloadWhenUp, next - now);
  })();

  // Dim to 20% after N minutes of Intermission.
  function scheduleDim() {
    clearTimeout(dimTimer);
    var minutes = +cfg.dimAfterMinutes || 0;
    if (minutes > 0) { dimTimer = setTimeout(function () { stage.classList.add('dimmed'); }, minutes * 60000); }
  }
  function undim() {
    clearTimeout(dimTimer);
    stage.classList.remove('dimmed');
  }

  // OLED care: in Intermission the whole frame drifts by up to 8 px every 10 minutes.
  var driftTimer = null;
  function setDrift(on) {
    clearInterval(driftTimer);
    driftTimer = null;
    if (!on) {
      drift.style.setProperty('--dx', '0px');
      drift.style.setProperty('--dy', '0px');
      return;
    }
    driftTimer = setInterval(function () {
      drift.style.setProperty('--dx', Math.round(Math.random() * 16 - 8) + 'px');
      drift.style.setProperty('--dy', Math.round(Math.random() * 16 - 8) + 'px');
    }, 600000);
  }

  // A faint velvet nap: 256 px of noise drawn once, tiled at 6% opacity.
  function velvetNoise() {
    try {
      var c = document.createElement('canvas');
      c.width = c.height = 256;
      var ctx = c.getContext('2d');
      var img = ctx.createImageData(256, 256);
      for (var i = 0; i < img.data.length; i += 4) {
        var v = Math.random() * 255 | 0;
        img.data[i] = v; img.data[i + 1] = v * 0.8 | 0; img.data[i + 2] = v * 0.7 | 0; img.data[i + 3] = 255;
      }
      ctx.putImageData(img, 0, 0);
      stage.style.setProperty('--noise', 'url(' + c.toDataURL('image/png') + ')');
    } catch (e) { /* no canvas: no texture */ }
  }

  // ---------------------------------------------------------------- start

  function hasFlexGap() {
    var box = document.createElement('div');
    box.style.cssText = 'position:absolute;visibility:hidden;display:flex;flex-direction:column;row-gap:1px';
    box.appendChild(document.createElement('div'));
    box.appendChild(document.createElement('div'));
    document.body.appendChild(box);
    var ok = box.scrollHeight === 1;
    document.body.removeChild(box);
    return ok;
  }
  // iOS drags and bounces even a page that does not scroll.
  if (legacyIpad) {
    document.addEventListener('touchmove', function (e) { if (e.cancelable) { e.preventDefault(); } }, { passive: false });
  }

  var resizeTimer = null;
  // Older iOS reports the new size a moment after turning.
  window.addEventListener('orientationchange', function () { setTimeout(onResize, 500); });
  window.addEventListener('resize', onResize);
  function onResize() {
    clearTimeout(resizeTimer);
    resizeTimer = setTimeout(function () {
      var before = geo.mode;
      layout();
      if (current) { renderInfo(current, 'none'); }
      if (before !== geo.mode && current) { var s = current; current = null; apply(s); }
    }, 150);
  }

  velvetNoise();
  layout();
  setVisual('placeholder');
  setHeader(HEADERS.playing);
  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(function () { fitHeader(); fitTitle(); });
  }
  connect();
  if (!window.EventSource) { startPolling(); } else { poll(); }

  // Hooks for screenshots and debugging in a desktop browser.
  window.marquee = { apply: apply, showError: showError, layout: layout };
})();
