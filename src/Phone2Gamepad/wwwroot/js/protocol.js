// Binary protocol aligned with Phone2Gamepad.Protocol.ProtocolCodec (Little-Endian)
window.P2GProtocol = (() => {
  const INPUT_FRAME_SIZE = 12;
  const PING_FRAME_SIZE = 9;
  const RUMBLE_FRAME_SIZE = 2;
  const PING_TYPE = 0x01;
  const PONG_TYPE = 0x02;

  const BUTTONS = Object.freeze({
    DPAD_UP: 0x0001,
    DPAD_DOWN: 0x0002,
    DPAD_LEFT: 0x0004,
    DPAD_RIGHT: 0x0008,
    START: 0x0010,
    BACK: 0x0020,
    L3: 0x0040,
    R3: 0x0080,
    LB: 0x0100,
    RB: 0x0200,
    GUIDE: 0x0400,
    A: 0x1000,
    B: 0x2000,
    X: 0x4000,
    Y: 0x8000,
  });

  function clampInt16(v) {
    const scaled = Math.round(v * 32767);
    if (scaled > 32767) return 32767;
    if (scaled < -32768) return -32768;
    return scaled;
  }

  function encodeInputFrame(state, buffer) {
    const view = new DataView(buffer);
    view.setUint16(0, state.buttons & 0xffff, true);
    view.setUint8(2, state.lt & 0xff);
    view.setUint8(3, state.rt & 0xff);
    view.setInt16(4, clampInt16(state.lx), true);
    view.setInt16(6, clampInt16(state.ly), true);
    view.setInt16(8, clampInt16(state.rx), true);
    view.setInt16(10, clampInt16(state.ry), true);
    return buffer;
  }

  function isPingFrame(arrayBuffer) {
    if (arrayBuffer.byteLength !== PING_FRAME_SIZE) return false;
    return new Uint8Array(arrayBuffer)[0] === PING_TYPE;
  }

  function buildPongFrame(pingBuffer) {
    const out = new Uint8Array(pingBuffer.slice(0));
    out[0] = PONG_TYPE;
    return out.buffer;
  }

  function decodeRumbleFrame(arrayBuffer) {
    if (arrayBuffer.byteLength !== RUMBLE_FRAME_SIZE) return null;
    const bytes = new Uint8Array(arrayBuffer);
    return { large: bytes[0], small: bytes[1] };
  }

  return {
    INPUT_FRAME_SIZE,
    PING_FRAME_SIZE,
    RUMBLE_FRAME_SIZE,
    BUTTONS,
    encodeInputFrame,
    isPingFrame,
    buildPongFrame,
    decodeRumbleFrame,
  };
})();
