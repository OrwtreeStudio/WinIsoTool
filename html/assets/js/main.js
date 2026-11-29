/* =========================================================
   WinIsoTool 官网交互脚本
   - 主题切换（localStorage）
   - 移动端导航
   - 滚动动画 / 目录高亮
   - 代码复制
   - 命令行 Tab 切换
   - FAQ 手风琴
   ========================================================= */

(function () {
  "use strict";

  const root = document.documentElement;
  const header = document.getElementById("site-header");
  const navLinks = document.getElementById("nav-links");
  const navToggle = document.getElementById("nav-toggle");

  /* ---------- 主题 ---------- */

  const THEME_KEY = "winisotool-theme";

  function applyTheme(theme) {
    root.setAttribute("data-theme", theme);
    try {
      localStorage.setItem(THEME_KEY, theme);
    } catch (_) {
      /* 隐私模式下忽略 */
    }
  }

  function initTheme() {
    let saved = null;
    try {
      saved = localStorage.getItem(THEME_KEY);
    } catch (_) {}

    if (saved === "light" || saved === "dark") {
      root.setAttribute("data-theme", saved);
      return;
    }

    const prefersLight =
      window.matchMedia &&
      window.matchMedia("(prefers-color-scheme: light)").matches;
    root.setAttribute("data-theme", prefersLight ? "light" : "dark");
  }

  const themeToggle = document.getElementById("theme-toggle");
  if (themeToggle) {
    themeToggle.addEventListener("click", function () {
      const next = root.getAttribute("data-theme") === "light" ? "dark" : "light";
      applyTheme(next);
    });
  }

  initTheme();

  /* ---------- 顶部导航 ---------- */

  function onScrollHeader() {
    if (!header) return;
    header.classList.toggle("scrolled", window.scrollY > 8);
  }

  window.addEventListener("scroll", onScrollHeader, { passive: true });
  onScrollHeader();

  if (navToggle && navLinks) {
    navToggle.addEventListener("click", function () {
      const open = navLinks.classList.toggle("open");
      navToggle.setAttribute("aria-expanded", String(open));
    });

    navLinks.addEventListener("click", function (event) {
      if (event.target.closest("a")) {
        navLinks.classList.remove("open");
        navToggle.setAttribute("aria-expanded", "false");
      }
    });

    document.addEventListener("click", function (event) {
      if (!navLinks.classList.contains("open")) return;
      if (navLinks.contains(event.target) || navToggle.contains(event.target)) return;
      navLinks.classList.remove("open");
      navToggle.setAttribute("aria-expanded", "false");
    });
  }

  /* ---------- 滚动进入动画 ---------- */

  const revealItems = document.querySelectorAll(".reveal");

  if ("IntersectionObserver" in window) {
    const revealObserver = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (entry) {
          if (entry.isIntersecting) {
            entry.target.classList.add("visible");
            revealObserver.unobserve(entry.target);
          }
        });
      },
      { threshold: 0.12, rootMargin: "0px 0px -40px 0px" }
    );

    revealItems.forEach(function (item) {
      revealObserver.observe(item);
    });
  } else {
    revealItems.forEach(function (item) {
      item.classList.add("visible");
    });
  }

  /* ---------- 滚动高亮（顶部导航 + 文档目录） ---------- */

  const sections = Array.prototype.slice.call(
    document.querySelectorAll("section[id], div[id^='faq']")
  );

  const spyLinks = Array.prototype.slice.call(
    document.querySelectorAll('.nav-links a[href^="#"], .toc a[href^="#"]')
  );

  function updateSpy() {
    if (!sections.length || !spyLinks.length) return;

    const offset = window.scrollY + 140;
    let currentId = sections[0].id;

    sections.forEach(function (section) {
      if (section.offsetTop <= offset) currentId = section.id;
    });

    spyLinks.forEach(function (link) {
      const target = link.getAttribute("href").slice(1);
      link.classList.toggle("active", target === currentId);
    });
  }

  if (sections.length) {
    window.addEventListener("scroll", updateSpy, { passive: true });
    updateSpy();
  }

  /* ---------- 代码复制 ---------- */

  function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      return navigator.clipboard.writeText(text);
    }

    return new Promise(function (resolve, reject) {
      try {
        const area = document.createElement("textarea");
        area.value = text;
        area.setAttribute("readonly", "");
        area.style.position = "fixed";
        area.style.top = "-1000px";
        area.style.opacity = "0";
        document.body.appendChild(area);
        area.select();
        const ok = document.execCommand("copy");
        document.body.removeChild(area);
        ok ? resolve() : reject(new Error("copy failed"));
      } catch (error) {
        reject(error);
      }
    });
  }

  document.querySelectorAll(".copy-btn[data-copy]").forEach(function (button) {
    const original = button.innerHTML;

    button.addEventListener("click", function () {
      copyText(button.getAttribute("data-copy"))
        .then(function () {
          button.classList.add("copied");
          button.innerHTML = "已复制";
          window.setTimeout(function () {
            button.classList.remove("copied");
            button.innerHTML = original;
          }, 1600);
        })
        .catch(function () {
          button.innerHTML = "复制失败";
          window.setTimeout(function () {
            button.innerHTML = original;
          }, 1600);
        });
    });
  });

  /* ---------- 命令行 Tab ---------- */

  document.querySelectorAll(".cli-panel").forEach(function (panel) {
    const tabs = panel.querySelectorAll(".cli-tab");
    const panels = panel.querySelectorAll(".tab-panel");

    tabs.forEach(function (tab) {
      tab.addEventListener("click", function () {
        const name = tab.getAttribute("data-tab");

        tabs.forEach(function (item) {
          item.classList.toggle("active", item === tab);
          item.setAttribute("aria-selected", String(item === tab));
        });

        panels.forEach(function (item) {
          item.classList.toggle("active", item.getAttribute("data-panel") === name);
        });
      });
    });
  });

  /* ---------- FAQ ---------- */

  document.querySelectorAll(".faq-item").forEach(function (item) {
    const question = item.querySelector(".faq-q");
    const answer = item.querySelector(".faq-a");
    if (!question || !answer) return;

    question.addEventListener("click", function () {
      const isOpen = item.classList.contains("open");

      // 手风琴：同一时间只展开一项
      document.querySelectorAll(".faq-item.open").forEach(function (other) {
        if (other === item) return;
        other.classList.remove("open");
        const otherAnswer = other.querySelector(".faq-a");
        const otherQuestion = other.querySelector(".faq-q");
        if (otherAnswer) otherAnswer.style.maxHeight = null;
        if (otherQuestion) otherQuestion.setAttribute("aria-expanded", "false");
      });

      item.classList.toggle("open", !isOpen);
      question.setAttribute("aria-expanded", String(!isOpen));
      answer.style.maxHeight = !isOpen ? answer.scrollHeight + "px" : null;
    });
  });

  /* ---------- 阅读进度条 ---------- */

  const progressBar = document.createElement("div");
  progressBar.className = "read-progress";
  document.body.appendChild(progressBar);

  function updateProgress() {
    const doc = document.documentElement;
    const max = doc.scrollHeight - doc.clientHeight;
    const percent = max > 0 ? (doc.scrollTop / max) * 100 : 0;
    progressBar.style.width = percent.toFixed(2) + "%";
  }

  window.addEventListener("scroll", updateProgress, { passive: true });
  window.addEventListener("resize", updateProgress, { passive: true });
  updateProgress();

  /* ---------- 回到顶部 ---------- */

  const backTop = document.createElement("button");
  backTop.className = "back-top";
  backTop.setAttribute("aria-label", "回到顶部");
  backTop.setAttribute("title", "回到顶部");
  backTop.innerHTML =
    '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" ' +
    'stroke-linecap="round" stroke-linejoin="round"><path d="M12 19V5M5 12l7-7 7 7"/></svg>';
  document.body.appendChild(backTop);

  backTop.addEventListener("click", function () {
    const reduce =
      window.matchMedia &&
      window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    window.scrollTo({ top: 0, behavior: reduce ? "auto" : "smooth" });
  });

  function toggleBackTop() {
    backTop.classList.toggle("show", window.scrollY > 480);
  }

  window.addEventListener("scroll", toggleBackTop, { passive: true });
  toggleBackTop();

  /* ---------- 数字滚动 ---------- */

  function animateNumber(element) {
    const text = element.textContent.trim();
    const match = text.match(/^(\d+)(.*)$/);
    if (!match) return;

    const target = parseInt(match[1], 10);
    const suffix = match[2] || "";
    const start = performance.now();
    const duration = 900;

    if (target <= 0) return;

    function frame(now) {
      const t = Math.min(1, (now - start) / duration);
      const eased = 1 - Math.pow(1 - t, 3);
      element.textContent = Math.round(target * eased) + suffix;
      if (t < 1) window.requestAnimationFrame(frame);
    }

    window.requestAnimationFrame(frame);
  }

  const statNumbers = document.querySelectorAll(".stat b");
  const reduceMotionForNumbers =
    window.matchMedia &&
    window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  if (statNumbers.length && !reduceMotionForNumbers && "IntersectionObserver" in window) {
    const numberObserver = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (entry) {
          if (!entry.isIntersecting) return;
          numberObserver.unobserve(entry.target);
          animateNumber(entry.target);
        });
      },
      { threshold: 0.7 }
    );

    statNumbers.forEach(function (item) {
      numberObserver.observe(item);
    });
  }

  /* ---------- 年份 ---------- */

  const year = document.getElementById("year");
  if (year) year.textContent = String(new Date().getFullYear());
})();
