// Screen Wake Lock helper: uses native Wake Lock API on HTTPS,
// falls back to a tiny hidden silent looping video on HTTP LAN pages.
window.P2GWakeLock = (() => {
  // Minimal valid 1-frame silent MP4 (base64)
  const SILENT_MP4 =
    'data:video/mp4;base64,AAAAIGZ0eXBpc29tAAACAGlzb21pc28yYXZjMW1wNDEAAAAIZnJlZQAAAu1tZGF0AAACrgYF//+q3EXpvebZSLeWLNgg2SPu73gyNjQgLSBjb3JlIDE0OCByMjY0MyA1YzY1NzA0IC0gSC4yNjQvTVBFRy00IEFWQyBjb2RlYyAtIENvcHlyaWdodCAyMDAzLTIwMTUgLSBodHRwOi8vd3d3LnZpZGVvbGFuLm9yZy94MjY0Lmh0bWwgLSBvcHRpb25zOiBjYWJhYz0xIHJlZj0zIGRlYmxvY2s9MTowOjAgYW5hbHlzZT0weDM6MHgxMTMgbWU9aGV4IHN1Ym1lPTcgcHN5PTEgcHN5X3JkPTEuMDA6MC4wMCBtaXhlZF9yZWY9MSBtZV9yYW5nZT0xNiBjaHJvbWFfbWU9MSB0cmVsbGlzPTEgOHg4ZGN0PTEgY3FtPTAgZGVhZHpvbmU9MjEsMTEgZmFzdF9wc2tpcD0xIGNocm9tYV9xcF9vZmZzZXQ9LTIgdGhyZWFkcz0xIGxvb2thaGVhZF90aHJlYWRzPTEgc2xpY2VkX3RocmVhZHM9MCBucj0wIGRlY2ltYXRlPTEgaW50ZXJsYWNlZD0wIGJsdXJheV9jb21wYXQ9MCBjb25zdHJhaW5lZF9pbnRyYT0wIGJmcmFtZXM9MyBiX3B5cmFtaWQ9MiBiX2FkYXB0PTEgYl9iaWFzPTAgZGlyZWN0PTEgd2VpZ2h0Yj0xIG9wZW5fZ29wPTAgd2VpZ2h0cD0yIGtleWludD0yNTAga2V5aW50X21pbj0yNSBzY2VuZWN1dD00MCBpbnRyYV9yZWZyZXNoPTAgcmNfbG9va2FoZWFkPTQwIHJjPWNyZiBtYnRyZWU9MSBjcmY9MjMuMCBxY29tcD0wLjYwIHFwbWluPTAgcXBtYXg9NjkgcXBzdGVwPTQgaXBfcmF0aW89MS40MCBhcT0xOjEuMDAAgAAAB21kYXQAAAE=';

  let enabled = true;
  let nativeLock = null;
  let videoEl = null;

  function ensureVideo() {
    if (videoEl) return videoEl;
    videoEl = document.createElement('video');
    videoEl.setAttribute('playsinline', '');
    videoEl.setAttribute('muted', '');
    videoEl.muted = true;
    videoEl.loop = true;
    videoEl.src = SILENT_MP4;
    videoEl.style.cssText = 'position:fixed;width:1px;height:1px;opacity:0.001;pointer-events:none;bottom:0;left:0;';
    document.body.appendChild(videoEl);
    return videoEl;
  }

  async function enable() {
    enabled = true;
    if ('wakeLock' in navigator) {
      try {
        nativeLock = await navigator.wakeLock.request('screen');
        nativeLock.addEventListener('release', () => { nativeLock = null; });
        return;
      } catch {
        // Fallback to silent video (typical on http:// LAN)
      }
    }
    try {
      const v = ensureVideo();
      await v.play();
    } catch {
      // Needs a user gesture first; will retry on next pointerdown
    }
  }

  async function disable() {
    enabled = false;
    if (nativeLock) {
      try { await nativeLock.release(); } catch { /* ignore */ }
      nativeLock = null;
    }
    if (videoEl) {
      try { videoEl.pause(); } catch { /* ignore */ }
    }
  }

  function kickOnGesture() {
    if (!enabled) return;
    if (!nativeLock && (!videoEl || videoEl.paused)) {
      enable();
    }
  }

  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible' && enabled) {
      enable();
    }
  });

  return { enable, disable, kickOnGesture };
})();
