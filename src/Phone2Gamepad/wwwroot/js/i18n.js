// Lightweight Chinese / English i18n for Phone2Gamepad mobile web UI
window.P2GI18n = (() => {
  const STORAGE_KEY = 'p2g_lang_v1';

  const DICT = {
    zh: {
      langBtn: '🌐 EN',
      connecting: '连接中...',
      connected: '已连接 PC · WS',
      connectedUdp: '已连接 PC · UDP 极速',
      disconnected: '已断开 · 重连中',
      disconnectedReason: '断开 ({0})',
      kickedByHost: '已被主机断开 · 点此重连',
      fullscreen: '⛶ 全屏',
      exitFullscreen: '退出全屏',
      layout: '布局',
      settings: '设置',
      editorHint: '点选按键拖拽移动',
      editorSelected: '已选：{0}',
      presetDefault: '标准布局',
      presetItTakes2: '双人成行布局',
      presetClaw4: '四指爪式布局',
      reset: '重置',
      doneSave: '完成保存',
      size: '大小',
      opacity: '透明',
      visible: '显示',
      settingsTitle: '手柄设置',
      close: '关闭',
      deviceName: '设备名称（显示在 PC 端）',
      deviceNamePlaceholder: '如：我的手机',
      stickMode: '摇杆模式',
      stickFloating: '浮动摇杆（落点即圆心）',
      stickFixed: '固定摇杆',
      deadzone: '摇杆死区',
      ltToggle: 'LT 扳机切换模式（点击锁定/松开）',
      rtToggle: 'RT 扳机切换模式（点击锁定/松开）',
      haptics: '按键震动强度',
      hapticsOff: '关闭',
      hapticsLight: '轻 (15ms)',
      hapticsMedium: '中 (25ms)',
      hapticsStrong: '强 (40ms)',
      testHaptics: '测试',
      hapticsOk: '✅ 已触发震动。若仍无感，请检查手机系统“触感反馈/触摸振动”是否开启。',
      hapticsBlocked: '⚠️ 当前浏览器拦截了网页震动，Android 建议使用 Chrome 浏览器以获得完整震动体验。',
      hapticsIos: 'ℹ️ 已尝试触发 iOS 17.4+ 原生触感。iOS Safari 不开放标准震动 API，请确认系统 ≥ iOS 17.4 且开启了“系统触感反馈”。',
      hapticsUnsupported: '⚠️ 当前浏览器不支持网页震动 API，Android 建议改用 Chrome 浏览器打开。',
      fsGuideTitle: '如何进入全屏模式',
      fsGuideIos: 'iOS Safari 不允许网页直接全屏，只需一步即可真全屏：\n1. 点击 Safari 底部中间的「分享」按钮 (↑)\n2. 向下滑选择「添加到主屏幕」\n3. 从桌面图标打开即可 100% 无地址栏全屏！',
      fsGuideOther: '当前浏览器限制了网页自动全屏，请在浏览器菜单中手动开启“全屏浏览”，或改用 Chrome 浏览器打开。',
      rumble: '接收 PC 游戏马达震动',
      wakelock: '防息屏保活',
      portraitTitle: '请横屏握持手机',
      portraitDesc: '横屏模式下摇杆与按键手感最佳。iOS 用户可将网页“添加到主屏幕”实现全屏。',
      portraitContinue: '仍然继续',
      defaultIphone: 'iPhone 手柄',
      defaultIpad: 'iPad 手柄',
      defaultAndroid: 'Android 手柄',
      defaultPhone: '手机手柄',
    },
    en: {
      langBtn: '🌐 中文',
      connecting: 'Connecting...',
      connected: 'Connected · WS',
      connectedUdp: 'Connected · UDP Fast',
      disconnected: 'Disconnected · Retrying',
      disconnectedReason: 'Closed ({0})',
      kickedByHost: 'Disconnected by host · Tap to reconnect',
      fullscreen: '⛶ Full',
      exitFullscreen: 'Exit Full',
      layout: 'Layout',
      settings: 'Settings',
      editorHint: 'Tap a control & drag to move',
      editorSelected: 'Selected: {0}',
      presetDefault: 'Standard',
      presetItTakes2: 'It Takes Two',
      presetClaw4: '4-Finger Claw',
      reset: 'Reset',
      doneSave: 'Save',
      size: 'Size',
      opacity: 'Opacity',
      visible: 'Show',
      settingsTitle: 'Gamepad Settings',
      close: 'Close',
      deviceName: 'Device Name (shown on PC)',
      deviceNamePlaceholder: 'e.g. My Phone',
      stickMode: 'Joystick Mode',
      stickFloating: 'Floating (touch = center)',
      stickFixed: 'Fixed Position',
      deadzone: 'Stick Deadzone',
      ltToggle: 'LT Toggle Mode (tap to lock/unlock)',
      rtToggle: 'RT Toggle Mode (tap to lock/unlock)',
      haptics: 'Button Vibration',
      hapticsOff: 'Off',
      hapticsLight: 'Light (15ms)',
      hapticsMedium: 'Medium (25ms)',
      hapticsStrong: 'Strong (40ms)',
      testHaptics: 'Test',
      hapticsOk: '✅ Vibration triggered. If you felt nothing, check your phone\'s system "Touch Vibration / Haptics" setting.',
      hapticsBlocked: '⚠️ This browser blocked web vibration. On Android, Chrome is recommended for full vibration support.',
      hapticsIos: 'ℹ️ Triggered iOS 17.4+ switch haptics. iOS Safari lacks the standard Vibration API; requires iOS 17.4+ with System Haptics enabled.',
      hapticsUnsupported: '⚠️ This browser does not support Web Vibration API. On Android, use Chrome for vibration feedback.',
      fsGuideTitle: 'How to Enter Fullscreen',
      fsGuideIos: 'iOS Safari blocks direct web fullscreen. Get true fullscreen in 1 step:\n1. Tap the Share button (↑) at the bottom of Safari\n2. Choose "Add to Home Screen"\n3. Open from your Home Screen icon for 100% fullscreen!',
      fsGuideOther: 'This browser restricts automatic fullscreen. Enable fullscreen in your browser menu or open this page in Chrome.',
      rumble: 'PC Game Motor Rumble',
      wakelock: 'Keep Screen Awake',
      portraitTitle: 'Rotate to Landscape',
      portraitDesc: 'Landscape mode gives the best layout. On iOS, use "Add to Home Screen" for full screen.',
      portraitContinue: 'Continue Anyway',
      defaultIphone: 'iPhone Gamepad',
      defaultIpad: 'iPad Gamepad',
      defaultAndroid: 'Android Gamepad',
      defaultPhone: 'Phone Gamepad',
    },
  };

  function detectInitialLang() {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      if (saved === 'zh' || saved === 'en') return saved;
    } catch { /* ignore */ }
    return (navigator.language || '').toLowerCase().startsWith('zh') ? 'zh' : 'en';
  }

  let lang = detectInitialLang();
  const listeners = new Set();

  function t(key, ...args) {
    let str = (DICT[lang] && DICT[lang][key]) || DICT.zh[key] || key;
    args.forEach((arg, idx) => {
      str = str.replace(`{${idx}}`, String(arg));
    });
    return str;
  }

  function applyDom() {
    document.documentElement.lang = lang === 'zh' ? 'zh-CN' : 'en';
    document.querySelectorAll('[data-i18n]').forEach((el) => {
      el.textContent = t(el.dataset.i18n);
    });
    document.querySelectorAll('[data-i18n-placeholder]').forEach((el) => {
      el.placeholder = t(el.dataset.i18nPlaceholder);
    });
    const btn = document.getElementById('btn-lang');
    if (btn) btn.textContent = t('langBtn');
  }

  function setLang(next) {
    if (next !== 'zh' && next !== 'en') return;
    lang = next;
    try { localStorage.setItem(STORAGE_KEY, lang); } catch { /* ignore */ }
    applyDom();
    listeners.forEach((fn) => fn(lang));
  }

  function toggle() {
    setLang(lang === 'zh' ? 'en' : 'zh');
  }

  function onChange(fn) {
    listeners.add(fn);
  }

  return {
    getLang: () => lang,
    t,
    setLang,
    toggle,
    applyDom,
    onChange,
  };
})();
