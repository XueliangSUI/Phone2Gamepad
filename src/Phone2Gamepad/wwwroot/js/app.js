// Main Phone2Gamepad mobile PWA controller:
// WebSocket binary streaming (60Hz active / 200ms keepalive), auto-reconnect, Ping/Pong, and rumble.
(() => {
  const SETTINGS_KEY = 'p2g_settings_v1';
  const CLIENT_ID_KEY = 'p2g_client_id_v1';
  const HOST_KICKED_CLOSE_CODE = 4001;

  const {
    INPUT_FRAME_SIZE,
    encodeInputFrame,
    isPingFrame,
    buildPongFrame,
    decodeRumbleFrame,
  } = window.P2GProtocol;

  const statusPill = document.querySelector('.status-pill');
  const connDot = document.getElementById('conn-dot');
  const connText = document.getElementById('conn-text');
  const settingsModal = document.getElementById('settings-modal');
  const portraitOverlay = document.getElementById('portrait-overlay');

  let ws = null;
  let rtcPc = null;
  let rtcDc = null;
  let reconnectTimer = null;
  let reconnectDelay = 500;
  let manualReconnectRequired = false;
  let dirty = true;
  let lastSentAt = 0;
  let portraitDismissed = false;

  const txBuffer = new ArrayBuffer(INPUT_FRAME_SIZE);

  function getOrCreateClientId() {
    let id = localStorage.getItem(CLIENT_ID_KEY);
    if (!id) {
      id = Math.random().toString(36).slice(2, 10) + Date.now().toString(36).slice(-4);
      localStorage.setItem(CLIENT_ID_KEY, id);
    }
    return id;
  }

  function defaultDeviceName() {
    const ua = navigator.userAgent;
    if (/iPhone/i.test(ua)) return window.P2GI18n.t('defaultIphone');
    if (/iPad/i.test(ua)) return window.P2GI18n.t('defaultIpad');
    if (/Android/i.test(ua)) return window.P2GI18n.t('defaultAndroid');
    return window.P2GI18n.t('defaultPhone');
  }

  function loadSettings() {
    const defaults = {
      deviceName: defaultDeviceName(),
      stickMode: 'floating',
      deadzone: 8,
      ltToggle: false,
      rtToggle: false,
      hapticsLevel: 'medium',
      rumble: true,
      wakelock: true,
    };
    try {
      const saved = JSON.parse(localStorage.getItem(SETTINGS_KEY) || '{}');
      return { ...defaults, ...saved };
    } catch {
      return defaults;
    }
  }

  let settings = loadSettings();

  function saveSettings() {
    try { localStorage.setItem(SETTINGS_KEY, JSON.stringify(settings)); } catch { /* ignore */ }
  }

  let lastStatusState = { mode: 'connecting', key: 'connecting', arg: '' };

  function setStatus(mode, key, arg = '') {
    lastStatusState = { mode, key, arg };
    connDot.className = `dot ${mode}`;
    connText.textContent = arg ? window.P2GI18n.t(key, arg) : window.P2GI18n.t(key);
    if (statusPill) {
      statusPill.classList.toggle('clickable', manualReconnectRequired);
    }
  }

  function isUdpOpen() {
    return Boolean(rtcDc && rtcDc.readyState === 'open');
  }

  function closeWebRtc() {
    if (rtcDc) {
      try { rtcDc.close(); } catch { /* ignore */ }
      rtcDc = null;
    }
    if (rtcPc) {
      try { rtcPc.close(); } catch { /* ignore */ }
      rtcPc = null;
    }
  }

  function sendCurrentState(isUrgent = false) {
    const now = performance.now();
    // Avoid flooding 120Hz+ stick move events; urgent button/trigger events always go out immediately
    if (!isUrgent && now - lastSentAt < 12) {
      dirty = true;
      return;
    }

    if (isUdpOpen()) {
      if (!isUrgent && rtcDc.bufferedAmount > 64) return;
      encodeInputFrame(window.P2GTouchEngine.getState(), txBuffer);
      try {
        rtcDc.send(txBuffer);
        dirty = false;
        lastSentAt = now;
        return;
      } catch { /* fallback to WS */ }
    }

    if (!ws || ws.readyState !== WebSocket.OPEN) return;
    if (!isUrgent && ws.bufferedAmount > 64) return;
    encodeInputFrame(window.P2GTouchEngine.getState(), txBuffer);
    ws.send(txBuffer);
    dirty = false;
    lastSentAt = now;
  }

  function handleIncomingBinary(arrayBuffer, replyFn) {
    if (isPingFrame(arrayBuffer)) {
      replyFn(buildPongFrame(arrayBuffer));
      return;
    }

    const rumble = decodeRumbleFrame(arrayBuffer);
    if (rumble) {
      handleRumble(rumble.large, rumble.small);
    }
  }

  async function startWebRtcUpgrade(socket) {
    if (typeof RTCPeerConnection === 'undefined') return;
    closeWebRtc();

    try {
      const pc = new RTCPeerConnection({ iceServers: [] });
      rtcPc = pc;

      const dc = pc.createDataChannel('gamepad', {
        ordered: false,
        maxRetransmits: 0,
      });
      dc.binaryType = 'arraybuffer';
      rtcDc = dc;

      dc.addEventListener('open', () => {
        if (rtcDc !== dc) return;
        setStatus('connected', 'connectedUdp');
        dirty = true;
        sendCurrentState(true);
      });

      dc.addEventListener('close', () => {
        if (rtcDc === dc) rtcDc = null;
        if (ws && ws.readyState === WebSocket.OPEN) {
          setStatus('connected', 'connected');
        }
      });

      dc.addEventListener('message', (ev) => {
        if (!(ev.data instanceof ArrayBuffer)) return;
        handleIncomingBinary(ev.data, (buf) => {
          if (dc.readyState === 'open') dc.send(buf);
        });
      });

      pc.addEventListener('icecandidate', (ev) => {
        if (ev.candidate && socket.readyState === WebSocket.OPEN) {
          socket.send(JSON.stringify({
            type: 'candidate',
            candidate: ev.candidate.candidate,
            sdpMid: ev.candidate.sdpMid,
            sdpMLineIndex: ev.candidate.sdpMLineIndex,
          }));
        }
      });

      const offer = await pc.createOffer();
      await pc.setLocalDescription(offer);
      if (socket.readyState === WebSocket.OPEN) {
        socket.send(JSON.stringify({ type: 'offer', sdp: offer.sdp }));
      }
    } catch {
      closeWebRtc();
    }
  }

  async function handleSignalingText(text) {
    if (!rtcPc) return;
    try {
      const msg = JSON.parse(text);
      if (msg.type === 'answer' && msg.sdp) {
        await rtcPc.setRemoteDescription({ type: 'answer', sdp: msg.sdp });
      } else if (msg.type === 'candidate' && msg.candidate) {
        await rtcPc.addIceCandidate({
          candidate: msg.candidate,
          sdpMid: msg.sdpMid ?? '0',
          sdpMLineIndex: msg.sdpMLineIndex ?? 0,
        });
      }
    } catch { /* ignore signaling errors; WS fallback remains active */ }
  }

  function handleRumble(large, small) {
    window.P2GHaptics.gameRumble(large, small, settings.rumble);
  }

  function connectWebSocket() {
    manualReconnectRequired = false;
    if (reconnectTimer) {
      clearTimeout(reconnectTimer);
      reconnectTimer = null;
    }
    closeWebRtc();

    const proto = location.protocol === 'https:' ? 'wss:' : 'ws:';
    const clientId = encodeURIComponent(getOrCreateClientId());
    const name = encodeURIComponent(settings.deviceName || defaultDeviceName());
    const url = `${proto}//${location.host}/ws?id=${clientId}&name=${name}`;

    setStatus('connecting', 'connecting');
    const socket = new WebSocket(url);
    socket.binaryType = 'arraybuffer';
    ws = socket;

    socket.addEventListener('open', () => {
      reconnectDelay = 500;
      setStatus('connected', 'connected');
      dirty = true;
      sendCurrentState(true);
      startWebRtcUpgrade(socket);
    });

    socket.addEventListener('message', (ev) => {
      if (typeof ev.data === 'string') {
        handleSignalingText(ev.data);
        return;
      }
      if (!(ev.data instanceof ArrayBuffer)) return;

      handleIncomingBinary(ev.data, (buf) => {
        if (socket.readyState === WebSocket.OPEN) socket.send(buf);
      });
    });

    socket.addEventListener('close', (ev) => {
      if (ws === socket) ws = null;
      closeWebRtc();

      const kickedByHost =
        ev.code === HOST_KICKED_CLOSE_CODE ||
        ev.reason === 'Disconnected by host';
      if (kickedByHost) {
        manualReconnectRequired = true;
        window.P2GTouchEngine.resetAll();
        setStatus('disconnected', 'kickedByHost');
        return;
      }

      if (ev.reason) setStatus('disconnected', 'disconnectedReason', ev.reason);
      else setStatus('disconnected', 'disconnected');
      reconnectTimer = setTimeout(connectWebSocket, reconnectDelay);
      reconnectDelay = Math.min(3000, reconnectDelay + 500);
    });

    socket.addEventListener('error', () => {
      try { socket.close(); } catch { /* ignore */ }
    });
  }

  function isStateActive(st) {
    return st.buttons !== 0 || st.lt !== 0 || st.rt !== 0 ||
      st.lx !== 0 || st.ly !== 0 || st.rx !== 0 || st.ry !== 0;
  }

  // 60Hz active / 40Hz (25ms) idle keepalive: keeps phone Wi-Fi modem awake in CAM mode
  // without overflowing send buffers.
  setInterval(() => {
    if (!isUdpOpen() && (!ws || ws.readyState !== WebSocket.OPEN)) return;
    const now = performance.now();
    if (dirty) {
      sendCurrentState(false);
    } else if (isStateActive(window.P2GTouchEngine.getState())) {
      sendCurrentState(false);
    } else if (now - lastSentAt >= 25) {
      sendCurrentState(false);
    }
  }, 16);

  function applySettingsToEngine() {
    window.P2GTouchEngine.setOptions({
      stickMode: settings.stickMode,
      deadzone: settings.deadzone / 100,
      ltToggle: settings.ltToggle,
      rtToggle: settings.rtToggle,
      hapticsLevel: settings.hapticsLevel || 'medium',
    });
    if (settings.wakelock) window.P2GWakeLock.enable();
    else window.P2GWakeLock.disable();
  }

  function initSettingsUi() {
    const elName = document.getElementById('opt-device-name');
    const elStickMode = document.getElementById('opt-stick-mode');
    const elDeadzone = document.getElementById('opt-deadzone');
    const elDeadzoneVal = document.getElementById('deadzone-val');
    const elLtToggle = document.getElementById('opt-lt-toggle');
    const elRtToggle = document.getElementById('opt-rt-toggle');
    const elHapticsLevel = document.getElementById('opt-haptics-level');
    const elTestHaptics = document.getElementById('btn-test-haptics');
    const elRumble = document.getElementById('opt-rumble');
    const elWakeLock = document.getElementById('opt-wakelock');

    elName.value = settings.deviceName;
    elStickMode.value = settings.stickMode;
    elDeadzone.value = settings.deadzone;
    elDeadzoneVal.textContent = `${settings.deadzone}%`;
    elLtToggle.checked = settings.ltToggle;
    elRtToggle.checked = settings.rtToggle;
    elHapticsLevel.value = settings.hapticsLevel || 'medium';
    elRumble.checked = settings.rumble;
    elWakeLock.checked = settings.wakelock;

    let nameChanged = false;
    elName.addEventListener('change', () => {
      settings.deviceName = elName.value.trim() || defaultDeviceName();
      nameChanged = true;
      saveSettings();
    });
    elStickMode.addEventListener('change', () => {
      settings.stickMode = elStickMode.value;
      saveSettings();
      applySettingsToEngine();
    });
    elDeadzone.addEventListener('input', () => {
      settings.deadzone = parseInt(elDeadzone.value, 10);
      elDeadzoneVal.textContent = `${settings.deadzone}%`;
      saveSettings();
      applySettingsToEngine();
    });
    elLtToggle.addEventListener('change', () => {
      settings.ltToggle = elLtToggle.checked;
      saveSettings();
      applySettingsToEngine();
    });
    elRtToggle.addEventListener('change', () => {
      settings.rtToggle = elRtToggle.checked;
      saveSettings();
      applySettingsToEngine();
    });
    elHapticsLevel.addEventListener('change', () => {
      settings.hapticsLevel = elHapticsLevel.value;
      saveSettings();
      applySettingsToEngine();
      window.P2GHaptics.tap(settings.hapticsLevel);
    });
    elTestHaptics.addEventListener('click', () => {
      const result = window.P2GHaptics.test(settings.hapticsLevel === 'off' ? 'medium' : settings.hapticsLevel);
      const hintEl = document.getElementById('haptics-hint');
      if (!hintEl) return;
      const keyMap = {
        vibrate_ok: 'hapticsOk',
        vibrate_blocked: 'hapticsBlocked',
        ios_taptic: 'hapticsIos',
        unsupported: 'hapticsUnsupported',
      };
      hintEl.textContent = window.P2GI18n.t(keyMap[result] || 'hapticsUnsupported');
      hintEl.classList.remove('hidden');
    });
    elRumble.addEventListener('change', () => {
      settings.rumble = elRumble.checked;
      saveSettings();
    });
    elWakeLock.addEventListener('change', () => {
      settings.wakelock = elWakeLock.checked;
      saveSettings();
      applySettingsToEngine();
    });

    document.getElementById('btn-settings').addEventListener('click', () => {
      nameChanged = false;
      settingsModal.classList.remove('hidden');
    });
    document.getElementById('btn-close-settings').addEventListener('click', () => {
      settingsModal.classList.add('hidden');
      if (nameChanged && ws) {
        ws.close();
      }
    });
  }

  function isInFullscreen() {
    if (
      document.fullscreenElement ||
      document.webkitFullscreenElement ||
      document.mozFullScreenElement ||
      document.msFullscreenElement ||
      window.navigator.standalone === true
    ) {
      return true;
    }

    if (
      window.matchMedia && (
        window.matchMedia('(display-mode: fullscreen)').matches ||
        window.matchMedia('(display-mode: standalone)').matches
      )
    ) {
      return true;
    }

    // Fallback geometric check for Android non-Chrome browsers (MIUI / Quark / UC / Firefox)
    // that use browser-native fullscreen without firing W3C fullscreenElement
    const isLandscape = window.innerWidth > window.innerHeight;
    if (isLandscape && screen.width && screen.height) {
      const physicalShortEdge = Math.min(screen.width, screen.height);
      if (physicalShortEdge > 0 && window.innerHeight >= physicalShortEdge * 0.93) {
        return true;
      }
    }

    return false;
  }

  function updateFullscreenButton() {
    const fsBtn = document.getElementById('btn-fullscreen');
    if (!fsBtn) return;
    const inFs = isInFullscreen();
    fsBtn.classList.toggle('highlight-fs', !inFs);
    fsBtn.textContent = inFs
      ? window.P2GI18n.t('exitFullscreen')
      : window.P2GI18n.t('fullscreen');
  }

  function showFullscreenGuide() {
    const modal = document.getElementById('fs-guide-modal');
    const body = document.getElementById('fs-guide-body');
    if (!modal || !body) return;
    body.style.whiteSpace = 'pre-line';
    body.textContent = window.P2GHaptics.isIOS
      ? window.P2GI18n.t('fsGuideIos')
      : window.P2GI18n.t('fsGuideOther');
    modal.classList.remove('hidden');
  }

  function initFullscreenAndOrientation() {
    const fsBtn = document.getElementById('btn-fullscreen');
    const closeFsGuide = document.getElementById('btn-close-fs-guide');
    if (closeFsGuide) {
      closeFsGuide.addEventListener('click', () => {
        document.getElementById('fs-guide-modal')?.classList.add('hidden');
      });
    }

    fsBtn.addEventListener('click', async () => {
      window.P2GWakeLock.kickOnGesture();
      const fsEl = document.fullscreenElement || document.webkitFullscreenElement || document.mozFullScreenElement || document.msFullscreenElement;
      try {
        if (!fsEl) {
          const el = document.documentElement;
          const req = el.requestFullscreen || el.webkitRequestFullscreen || el.mozRequestFullScreen || el.msRequestFullscreen;
          if (!req) {
            showFullscreenGuide();
            return;
          }
          await req.call(el);
          if (screen.orientation && screen.orientation.lock) {
            screen.orientation.lock('landscape').catch(() => {});
          }
        } else {
          const exit = document.exitFullscreen || document.webkitExitFullscreen || document.mozCancelFullScreen || document.msExitFullscreen;
          if (exit) await exit.call(document);
        }
      } catch {
        showFullscreenGuide();
      }
      setTimeout(updateFullscreenButton, 150);
    });

    document.addEventListener('fullscreenchange', updateFullscreenButton);
    document.addEventListener('webkitfullscreenchange', updateFullscreenButton);
    document.addEventListener('mozfullscreenchange', updateFullscreenButton);
    document.addEventListener('MSFullscreenChange', updateFullscreenButton);
    if (window.visualViewport) {
      window.visualViewport.addEventListener('resize', updateFullscreenButton);
    }
    window.addEventListener('orientationchange', () => setTimeout(updateFullscreenButton, 200));

    const checkOrientation = () => {
      updateFullscreenButton();
      if (portraitDismissed) {
        portraitOverlay.classList.add('hidden');
        return;
      }
      const isPortrait = window.innerHeight > window.innerWidth * 1.05;
      portraitOverlay.classList.toggle('hidden', !isPortrait);
    };

    document.getElementById('btn-dismiss-portrait').addEventListener('click', () => {
      portraitDismissed = true;
      portraitOverlay.classList.add('hidden');
    });

    window.addEventListener('resize', checkOrientation);
    checkOrientation();
  }

  // Bootstrap
  if (statusPill) {
    statusPill.addEventListener('click', () => {
      if (manualReconnectRequired) {
        reconnectDelay = 500;
        connectWebSocket();
      }
    });
  }
  document.getElementById('btn-lang').addEventListener('click', () => window.P2GI18n.toggle());
  window.P2GI18n.onChange(() => {
    setStatus(lastStatusState.mode, lastStatusState.key, lastStatusState.arg);
    updateFullscreenButton();
  });
  window.P2GI18n.applyDom();

  window.P2GLayoutEditor.init();
  window.P2GTouchEngine.init((_, isUrgent) => {
    dirty = true;
    sendCurrentState(isUrgent);
  });
  initSettingsUi();
  applySettingsToEngine();
  initFullscreenAndOrientation();
  connectWebSocket();
})();
