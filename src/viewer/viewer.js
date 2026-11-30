// ============================================================================
//  Plant Forge · окно просмотра (WebGL2, без внешних библиотек)
//
//  Свет как в демо: мягкий тёплый небосвод + солнце с мягкими тенями,
//  просвечивание тонких листьев и лепестков. Ветер считается в шейдере по
//  атрибуту «гибкости», поэтому меш не нужно пересобирать каждый кадр.
//  Управление: один палец — вращение, два — масштаб и сдвиг вверх-вниз,
//  двойное касание — показать растение целиком.
// ============================================================================

// ---------- матрицы (столбцами, как в WebGL) ----------
const M4 = {
  mul(a, b) {
    const o = new Float32Array(16);
    for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) {
      let s = 0;
      for (let k = 0; k < 4; k++) s += a[k * 4 + i] * b[j * 4 + k];
      o[j * 4 + i] = s;
    }
    return o;
  },
  persp(fovy, aspect, near, far, offY = 0) {
    const f = 1 / Math.tan(fovy / 2), nf = 1 / (near - far);
    // offY сдвигает картинку по вертикали (в долях экрана), не двигая камеру
    return new Float32Array([f / aspect, 0, 0, 0, 0, f, 0, 0, 0, offY, (far + near) * nf, -1, 0, 0, 2 * far * near * nf, 0]);
  },
  ortho(l, r, b, t, n, f) {
    return new Float32Array([2 / (r - l), 0, 0, 0, 0, 2 / (t - b), 0, 0, 0, 0, -2 / (f - n), 0,
      -(r + l) / (r - l), -(t + b) / (t - b), -(f + n) / (f - n), 1]);
  },
  look(e, c, up = [0, 1, 0]) {
    const z = nrm([e[0] - c[0], e[1] - c[1], e[2] - c[2]]);
    let x = crs(up, z);
    if (Math.hypot(...x) < 1e-6) x = crs([1, 0, 0], z);
    x = nrm(x);
    const y = crs(z, x);
    return new Float32Array([x[0], y[0], z[0], 0, x[1], y[1], z[1], 0, x[2], y[2], z[2], 0,
      -(x[0] * e[0] + x[1] * e[1] + x[2] * e[2]), -(y[0] * e[0] + y[1] * e[1] + y[2] * e[2]), -(z[0] * e[0] + z[1] * e[1] + z[2] * e[2]), 1]);
  },
};
const nrm = a => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
const crs = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const lin = h => { const n = parseInt(h.slice(1), 16); return [(n >> 16) & 255, (n >> 8) & 255, n & 255].map(v => { v /= 255; return v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); };

// ---------- шейдеры ----------
const WIND = `
uniform float uTime, uWind;
vec3 windOffset(vec3 p, vec3 n, vec3 f) {
  float ph = p.x * 0.8 + p.z * 0.6;
  float b = f.x * f.x * uWind;
  float s = sin(uTime * 0.9 + ph) * 0.65 + sin(uTime * 1.73 + ph * 1.7) * 0.35;
  vec3 off = vec3(0.92, 0.0, 0.38) * b * s * 0.035;
  off.y -= abs(b * s) * 0.006;
  off += n * f.y * uWind * 0.012 * sin(uTime * 3.3 + ph * 5.0 + p.y * 7.0);
  return p + off;
}`;
const SRGB = `
vec3 toSRGB(vec3 c) { c = clamp(c, 0.0, 1.0); return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }`;
const SHADOW = `
uniform highp sampler2DShadow uShadow;
float shadowAt(vec4 lp) {
  vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
  if (p.x < 0.0 || p.x > 1.0 || p.y < 0.0 || p.y > 1.0 || p.z > 1.0) return 1.0;
  vec2 ts = 1.0 / vec2(textureSize(uShadow, 0));
  float s = 0.0;
  for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
    s += texture(uShadow, vec3(p.xy + vec2(float(x), float(y)) * ts * 1.3, p.z - 0.0012));
  return s / 9.0;
}`;

const PLANT_VS = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNor; layout(location=2) in vec3 aCol; layout(location=3) in vec3 aFlex;
uniform mat4 uVP, uLVP;
out vec3 vN; out vec3 vC; out vec4 vL; out float vPart;
${WIND}
void main() {
  vec3 w = windOffset(aPos, aNor, aFlex);
  vN = aNor; vC = aCol; vPart = aFlex.z;
  vL = uLVP * vec4(w, 1.0);
  gl_Position = uVP * vec4(w, 1.0);
}`;
const PLANT_FS = `#version 300 es
precision highp float;
in vec3 vN; in vec3 vC; in vec4 vL; in float vPart;
uniform vec3 uL, uSky, uGround, uSun;
uniform float uSel, uSelAmt, uTime2;
out vec4 o;
${SHADOW}
${SRGB}
void main() {
  vec3 N = normalize(vN);
  if (!gl_FrontFacing) N = -N;
  float ndl = max(dot(N, uL), 0.0), tr = max(-dot(N, uL), 0.0);
  float sh = shadowAt(vL);
  vec3 hemi = mix(uGround, uSky, 0.5 * N.y + 0.5) * 1.5;
  vec3 light = hemi / 3.14159 + uSun * (2.6 / 3.14159 * ndl + 0.29 * tr) * mix(0.25, 1.0, sh);
  vec3 c = vC * light;
  if (uSelAmt > 0.0 && abs(vPart - uSel) < 0.5) {
    float p = 0.55 + 0.45 * sin(uTime2 * 6.0);
    c = mix(c, c * 1.35 + vec3(0.09, 0.06, 0.02), uSelAmt * p);
  }
  o = vec4(toSRGB(c), 1.0);
}`;
const DEPTH_VS = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNor; layout(location=3) in vec3 aFlex;
uniform mat4 uLVP;
${WIND}
void main() { gl_Position = uLVP * vec4(windOffset(aPos, aNor, aFlex), 1.0); }`;
const DEPTH_FS = `#version 300 es
precision mediump float; out vec4 o; void main() { o = vec4(1.0); }`;
const FLOOR_VS = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP, uLVP; uniform float uR;
out vec2 vP; out vec4 vL;
void main() { vec3 p = aPos * uR; vP = p.xz; vL = uLVP * vec4(p, 1.0); gl_Position = uVP * vec4(p, 1.0); }`;
const FLOOR_FS = `#version 300 es
precision highp float;
in vec2 vP; in vec4 vL;
uniform vec3 uCenter, uEdge, uShadowCol; uniform float uR, uContact, uContactR, uGrid;
out vec4 o;
${SHADOW}
${SRGB}
void main() {
  float r = length(vP);
  float spot = 1.0 - smoothstep(0.0, uR * 0.45, r);
  vec3 col = mix(uEdge, uCenter, spot * spot);
  vec2 g = abs(fract(vP / uGrid - 0.5) - 0.5) / fwidth(vP / uGrid);
  float line = 1.0 - min(min(g.x, g.y), 1.0);
  col = mix(col, col * 0.94, line * spot * 0.5);
  col *= 1.0 - uContact * 0.22 * exp(-r * r / (uContactR * uContactR));
  col = mix(col, uShadowCol, 0.2 * (1.0 - shadowAt(vL)));
  float a = 1.0 - smoothstep(uR * 0.35, uR, r);
  o = vec4(toSRGB(col) * a, a);
}`;

function compile(gl, vs, fs) {
  const mk = (t, s) => {
    const sh = gl.createShader(t); gl.shaderSource(sh, s); gl.compileShader(sh);
    if (!gl.getShaderParameter(sh, gl.COMPILE_STATUS)) throw new Error('Шейдер: ' + gl.getShaderInfoLog(sh));
    return sh;
  };
  const p = gl.createProgram();
  gl.attachShader(p, mk(gl.VERTEX_SHADER, vs)); gl.attachShader(p, mk(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('Программа: ' + gl.getProgramInfoLog(p));
  const u = {};
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < n; i++) { const inf = gl.getActiveUniform(p, i); u[inf.name.replace(/\[0\]$/, '')] = gl.getUniformLocation(p, inf.name); }
  return { p, u };
}

export class Viewer {
  constructor(canvas, opts = {}) {
    this.canvas = canvas;
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: true, premultipliedAlpha: true, preserveDrawingBuffer: !!opts.preserve });
    if (!gl) throw new Error('Браузер не поддерживает WebGL2 — редактору нужна 3D-графика');
    this.gl = gl;
    this.plant = compile(gl, PLANT_VS, PLANT_FS);
    this.depth = compile(gl, DEPTH_VS, DEPTH_FS);
    this.floor = compile(gl, FLOOR_VS, FLOOR_FS);

    // меш растения
    this.vao = gl.createVertexArray();
    this.bufs = [0, 1, 2, 3].map(() => gl.createBuffer());
    this.ibo = gl.createBuffer();
    gl.bindVertexArray(this.vao);
    this.bufs.forEach((b, i) => { gl.bindBuffer(gl.ARRAY_BUFFER, b); gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, 3, gl.FLOAT, false, 0, 0); });
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ibo);
    gl.bindVertexArray(null);
    this.count = 0;

    // пол — квадрат, обрезанный по кругу в шейдере
    this.floorVao = gl.createVertexArray();
    gl.bindVertexArray(this.floorVao);
    const fb = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, fb);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, -1, 1, 0, 1, -1, 0, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    gl.bindVertexArray(null);

    // карта теней
    this.shadowSize = opts.shadowSize || 1536;
    this.shadowTex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.shadowTex);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, this.shadowSize, this.shadowSize);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL);
    this.shadowFbo = gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, this.shadowTex, 0);
    gl.drawBuffers([gl.NONE]); gl.readBuffer(gl.NONE);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);

    // свет и цвета (как в демо)
    this.L = nrm([-3, 6, 4]);
    this.sky = lin('#fff4e6'); this.ground = lin('#c9b29c'); this.sun = lin('#fff0dc');
    this.floorCenter = lin('#e8dfd3'); this.floorEdge = lin('#d6c6b7'); this.shadowCol = lin('#6b5646');

    // камера
    this.cam = { az: 0.35, el: 0.22, dist: 6, ty: 1, fov: 38 * Math.PI / 180, screenY: 0.5 };
    this.vel = { az: 0, el: 0 };
    this.bounds = { min: [-0.5, 0, -0.5], max: [0.5, 1, 0.5] };
    this.wind = 1; this.sel = 0; this.selAmt = 0; this.selUntil = 0;
    this.contact = 0;
    this.dpr = Math.min(window.devicePixelRatio || 1, 2);
    this._bindInput();
    this.resize();
    if (window.ResizeObserver) new ResizeObserver(() => this.resize()).observe(canvas);
  }

  resize() {
    const r = this.canvas.getBoundingClientRect();
    const w = Math.max(1, Math.round(r.width * this.dpr)), h = Math.max(1, Math.round(r.height * this.dpr));
    if (this.canvas.width !== w || this.canvas.height !== h) { this.canvas.width = w; this.canvas.height = h; }
  }

  // загрузить меш из MeshBuilder
  setMesh(B) {
    const gl = this.gl;
    const arrs = [B.positions, B.normals, B.colors, B.flex];
    arrs.forEach((a, i) => { gl.bindBuffer(gl.ARRAY_BUFFER, this.bufs[i]); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(a), gl.DYNAMIC_DRAW); });
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ibo);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(B.indices), gl.DYNAMIC_DRAW);
    this.count = B.indices.length;
    if (B.vc) this.meshBounds = { min: B.min.slice(), max: B.max.slice() };
  }

  // какое растение «в кадре» — для теней, пола и автокадрирования
  setBounds(min, max) { this.bounds = { min: min.slice(), max: max.slice() }; }

  // показать растение целиком
  fit(min = this.bounds.min, max = this.bounds.max, keepAngles = true) {
    const h = Math.max(0.15, max[1]), w = Math.max(max[0] - min[0], max[2] - min[2], 0.15);
    const asp = this.canvas.width / Math.max(1, this.canvas.height);
    const half = Math.max(h * 0.55, (w * 0.6) / Math.max(0.5, asp));
    this.cam.ty = h * 0.47;
    this.cam.dist = half / Math.tan(this.cam.fov / 2) * 1.08 + w * 0.3;
    if (!keepAngles) { this.cam.az = 0.35; this.cam.el = 0.22; }
  }

  highlight(partIndex, seconds = 1.6) { this.sel = partIndex; this.selUntil = performance.now() + seconds * 1000; }

  get lodDistance() { return this.cam.dist; }

  _bindInput() {
    const c = this.canvas, pts = new Map();
    let last = null, lastTap = 0;
    c.style.touchAction = 'none';
    const span = () => { const v = [...pts.values()]; return Math.hypot(v[0].x - v[1].x, v[0].y - v[1].y); };
    const mid = () => { const v = [...pts.values()]; return { x: (v[0].x + v[1].x) / 2, y: (v[0].y + v[1].y) / 2 }; };
    c.addEventListener('pointerdown', e => {
      c.setPointerCapture(e.pointerId);
      pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
      last = pts.size === 2 ? { s: span(), m: mid() } : { x: e.clientX, y: e.clientY };
      this.vel.az = this.vel.el = 0;
      this.interacting = true;
      if (pts.size === 1) {
        const now = performance.now();
        if (now - lastTap < 300) this.fit();
        lastTap = now;
      }
      if (this.onInteract) this.onInteract();
    });
    c.addEventListener('pointermove', e => {
      if (!pts.has(e.pointerId)) return;
      pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (pts.size === 1 && last && 'x' in last && !(e.buttons & 2) && !e.shiftKey) {
        const dx = e.clientX - last.x, dy = e.clientY - last.y;
        this.vel.az = -dx * 0.008; this.vel.el = dy * 0.006;
        this.cam.az += this.vel.az; this.cam.el = Math.max(-0.05, Math.min(1.45, this.cam.el + this.vel.el));
        last = { x: e.clientX, y: e.clientY };
      } else if (pts.size === 1 && last && 'x' in last) { // правая кнопка / shift — сдвиг
        const dy = e.clientY - last.y;
        this.cam.ty = Math.max(0, this.cam.ty + dy * this.cam.dist * 0.0022);
        last = { x: e.clientX, y: e.clientY };
      } else if (pts.size === 2 && last && 's' in last) {
        const s = span(), m = mid();
        this.cam.dist = Math.max(0.15, Math.min(60, this.cam.dist * last.s / Math.max(1, s)));
        this.cam.ty = Math.max(0, this.cam.ty + (m.y - last.m.y) * this.cam.dist * 0.0022);
        last = { s, m };
      }
    });
    const up = e => {
      pts.delete(e.pointerId);
      last = pts.size === 1 ? (() => { const v = [...pts.values()][0]; return { x: v.x, y: v.y }; })() : null;
      if (!pts.size) this.interacting = false;
    };
    c.addEventListener('pointerup', up); c.addEventListener('pointercancel', up);
    c.addEventListener('contextmenu', e => e.preventDefault());
    c.addEventListener('wheel', e => {
      e.preventDefault();
      this.cam.dist = Math.max(0.15, Math.min(60, this.cam.dist * Math.exp(e.deltaY * 0.0012)));
      if (this.onInteract) this.onInteract();
    }, { passive: false });
  }

  render(time) {
    const gl = this.gl;
    this.resize();
    // инерция вращения
    if (!this.interacting) {
      this.cam.az += this.vel.az; this.cam.el = Math.max(-0.05, Math.min(1.45, this.cam.el + this.vel.el));
      this.vel.az *= 0.9; this.vel.el *= 0.85;
    }
    const W = this.canvas.width, H = this.canvas.height;
    const { az, el, dist, ty, fov } = this.cam;
    const eye = [Math.sin(az) * Math.cos(el) * dist, ty + Math.sin(el) * dist, Math.cos(az) * Math.cos(el) * dist];
    const view = M4.look(eye, [0, ty, 0]);
    const proj = M4.persp(fov, W / H, Math.max(0.01, dist * 0.01), dist * 6 + 30, 0);
    const vp = M4.mul(proj, view);

    // теневая камера по размеру растения
    const b = this.bounds;
    const cx = (b.min[0] + b.max[0]) / 2, cz = (b.min[2] + b.max[2]) / 2, cy = Math.max(0, b.max[1]) / 2;
    const rad = Math.max(0.4, Math.hypot(b.max[0] - b.min[0], Math.max(0.1, b.max[1]), b.max[2] - b.min[2]) * 0.62);
    const lp = [cx + this.L[0] * rad * 3, cy + this.L[1] * rad * 3, cz + this.L[2] * rad * 3];
    const lvp = M4.mul(M4.ortho(-rad * 1.35, rad * 1.35, -rad * 1.35, rad * 1.35, rad * 0.5, rad * 6), M4.look(lp, [cx, cy, cz], Math.abs(this.L[1]) > 0.99 ? [0, 0, 1] : [0, 1, 0]));

    const now = performance.now();
    this.selAmt = Math.max(0, Math.min(1, (this.selUntil - now) / 400));

    // 1. тени
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.viewport(0, 0, this.shadowSize, this.shadowSize);
    gl.clear(gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE);
    if (this.count) {
      gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(2.0, 4.0);
      gl.useProgram(this.depth.p);
      gl.uniformMatrix4fv(this.depth.u.uLVP, false, lvp);
      gl.uniform1f(this.depth.u.uTime, time); gl.uniform1f(this.depth.u.uWind, this.wind);
      gl.bindVertexArray(this.vao);
      gl.drawElements(gl.TRIANGLES, this.count, gl.UNSIGNED_INT, 0);
      gl.disable(gl.POLYGON_OFFSET_FILL);
    }
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);

    // 2. кадр
    gl.viewport(0, 0, W, H);
    gl.clearColor(0, 0, 0, 0);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.shadowTex);
    if (this.count) {
      const P = this.plant;
      gl.useProgram(P.p);
      gl.uniformMatrix4fv(P.u.uVP, false, vp); gl.uniformMatrix4fv(P.u.uLVP, false, lvp);
      gl.uniform1f(P.u.uTime, time); gl.uniform1f(P.u.uWind, this.wind); gl.uniform1f(P.u.uTime2, time);
      gl.uniform3fv(P.u.uL, this.L); gl.uniform3fv(P.u.uSky, this.sky); gl.uniform3fv(P.u.uGround, this.ground); gl.uniform3fv(P.u.uSun, this.sun);
      gl.uniform1f(P.u.uSel, this.sel); gl.uniform1f(P.u.uSelAmt, this.selAmt);
      gl.uniform1i(P.u.uShadow, 0);
      gl.bindVertexArray(this.vao);
      gl.drawElements(gl.TRIANGLES, this.count, gl.UNSIGNED_INT, 0);
    }
    // пол (прозрачный, рисуется после растения)
    const F = this.floor;
    const plantSize = Math.max(0.5, Math.hypot(b.max[0] - b.min[0], b.max[2] - b.min[2]), b.max[1] * 0.6);
    gl.useProgram(F.p);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.uniformMatrix4fv(F.u.uVP, false, vp); gl.uniformMatrix4fv(F.u.uLVP, false, lvp);
    gl.uniform1f(F.u.uR, Math.max(10, plantSize * 6));
    gl.uniform3fv(F.u.uCenter, this.floorCenter); gl.uniform3fv(F.u.uEdge, this.floorEdge); gl.uniform3fv(F.u.uShadowCol, this.shadowCol);
    gl.uniform1f(F.u.uContact, this.contact); gl.uniform1f(F.u.uContactR, Math.max(0.12, plantSize * 0.09));
    gl.uniform1f(F.u.uGrid, plantSize > 3 ? 1.0 : plantSize > 1.2 ? 0.5 : 0.25);
    gl.uniform1i(F.u.uShadow, 0);
    gl.bindVertexArray(this.floorVao);
    gl.drawArrays(gl.TRIANGLES, 0, 6);
    gl.depthMask(true); gl.disable(gl.BLEND);
    gl.bindVertexArray(null);
  }
}
