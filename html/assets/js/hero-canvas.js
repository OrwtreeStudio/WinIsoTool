/* =========================================================
   Hero 背景粒子网络
   - 自适应窗口尺寸与高清屏
   - 跟随主题切换颜色
   - 支持“减少动态效果”偏好
   ========================================================= */

(function () {
  "use strict";

  const canvas = document.getElementById("hero-canvas");
  if (!canvas) return;

  const ctx = canvas.getContext("2d");
  if (!ctx) return;

  const reduceMotion =
    window.matchMedia &&
    window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  let width = 0;
  let height = 0;
  let dpr = 1;
  let particles = [];
  let rafId = 0;
  let running = true;
  let theme = document.documentElement.getAttribute("data-theme") || "dark";

  const pointer = { x: -9999, y: -9999 };

  function palette() {
    return theme === "light"
      ? {
          dot: "rgba(79, 70, 229, 0.55)",
          line: "rgba(79, 70, 229, 0.16)",
          accent: "rgba(8, 145, 178, 0.5)"
        }
      : {
          dot: "rgba(148, 163, 184, 0.7)",
          line: "rgba(99, 102, 241, 0.2)",
          accent: "rgba(34, 211, 238, 0.7)"
        };
  }

  function resize() {
    const rect = canvas.parentElement.getBoundingClientRect();
    width = Math.max(320, rect.width);
    height = Math.max(360, rect.height);
    dpr = Math.min(window.devicePixelRatio || 1, 2);

    canvas.width = Math.floor(width * dpr);
    canvas.height = Math.floor(height * dpr);
    canvas.style.width = width + "px";
    canvas.style.height = height + "px";
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    seed();
  }

  function seed() {
    const count = Math.max(26, Math.min(64, Math.round((width * height) / 24000)));
    particles = [];

    for (let i = 0; i < count; i++) {
      particles.push({
        x: Math.random() * width,
        y: Math.random() * height,
        vx: (Math.random() - 0.5) * 0.28,
        vy: (Math.random() - 0.5) * 0.28,
        r: Math.random() * 1.7 + 0.8,
        accent: Math.random() > 0.82
      });
    }
  }

  function step() {
    if (!running) return;

    const colors = palette();
    ctx.clearRect(0, 0, width, height);

    for (let i = 0; i < particles.length; i++) {
      const p = particles[i];

      // 轻微跟随鼠标
      const dx = pointer.x - p.x;
      const dy = pointer.y - p.y;
      const dist2 = dx * dx + dy * dy;
      if (dist2 < 26000 && dist2 > 1) {
        const force = (26000 - dist2) / 26000;
        p.vx += (dx / Math.sqrt(dist2)) * force * 0.012;
        p.vy += (dy / Math.sqrt(dist2)) * force * 0.012;
      }

      p.x += p.vx;
      p.y += p.vy;

      // 速度阻尼，避免越来越快
      p.vx *= 0.995;
      p.vy *= 0.995;

      if (p.x < -20) p.x = width + 20;
      if (p.x > width + 20) p.x = -20;
      if (p.y < -20) p.y = height + 20;
      if (p.y > height + 20) p.y = -20;

      ctx.beginPath();
      ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
      ctx.fillStyle = p.accent ? colors.accent : colors.dot;
      ctx.fill();
    }

    // 粒子连线
    ctx.lineWidth = 1;
    for (let i = 0; i < particles.length; i++) {
      for (let j = i + 1; j < particles.length; j++) {
        const a = particles[i];
        const b = particles[j];
        const dx = a.x - b.x;
        const dy = a.y - b.y;
        const dist2 = dx * dx + dy * dy;

        if (dist2 < 15000) {
          const alpha = 1 - dist2 / 15000;
          ctx.strokeStyle = colors.line;
          ctx.globalAlpha = alpha;
          ctx.beginPath();
          ctx.moveTo(a.x, a.y);
          ctx.lineTo(b.x, b.y);
          ctx.stroke();
        }
      }
    }
    ctx.globalAlpha = 1;

    rafId = window.requestAnimationFrame(step);
  }

  canvas.addEventListener(
    "pointermove",
    function (event) {
      const rect = canvas.getBoundingClientRect();
      pointer.x = event.clientX - rect.left;
      pointer.y = event.clientY - rect.top;
    },
    { passive: true }
  );

  canvas.addEventListener(
    "pointerleave",
    function () {
      pointer.x = -9999;
      pointer.y = -9999;
    },
    { passive: true }
  );

  // 主题切换时更新颜色
  const observer = new MutationObserver(function () {
    theme = document.documentElement.getAttribute("data-theme") || "dark";
  });
  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["data-theme"]
  });

  window.addEventListener("resize", resize, { passive: true });

  document.addEventListener("visibilitychange", function () {
    if (document.hidden) {
      running = false;
      window.cancelAnimationFrame(rafId);
    } else {
      running = true;
      rafId = window.requestAnimationFrame(step);
    }
  });

  resize();

  if (reduceMotion) {
    // 静态绘制一次，不启动动画
    const colors = palette();
    ctx.clearRect(0, 0, width, height);
    particles.forEach(function (p) {
      ctx.beginPath();
      ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
      ctx.fillStyle = p.accent ? colors.accent : colors.dot;
      ctx.fill();
    });
  } else {
    rafId = window.requestAnimationFrame(step);
  }
})();
