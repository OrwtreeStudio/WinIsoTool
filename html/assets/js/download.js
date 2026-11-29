/* =========================================================
   下载页
   读取同目录 download.json：
   { "lasted": "<最新版地址>", "old": "<旧版地址>" }
   ========================================================= */

(function () {
  "use strict";

  const statusEl = document.getElementById("dl-status");
  const statusText = document.getElementById("dl-status-text");
  const hint = document.getElementById("dl-hint");

  if (!statusEl || !statusText) return;

  function setStatus(type, text) {
    statusEl.classList.remove("ok", "err");
    if (type) statusEl.classList.add(type);
    statusText.textContent = text;
  }

  function fileName(url) {
    try {
      const parsed = new URL(url, window.location.href);
      const parts = parsed.pathname.split("/").filter(Boolean);
      return decodeURIComponent(parts[parts.length - 1] || "");
    } catch (error) {
      return "";
    }
  }

  function versionOf(name) {
    const match = name.match(/v?(\d+(?:\.\d+){1,3})/i);
    return match ? match[1] : "";
  }

  function applyCard(prefix, rawUrl) {
    const link = document.getElementById(prefix + "-link");
    const copy = document.getElementById(prefix + "-copy");
    const fileBox = document.getElementById(prefix + "-file");
    const meta = document.getElementById(prefix + "-meta");

    if (!link || !copy || !fileBox || !meta) return;

    const label = fileBox.querySelector("span") || fileBox;
    const url = typeof rawUrl === "string" ? rawUrl.trim() : "";

    if (!url) {
      link.classList.add("disabled");
      link.setAttribute("aria-disabled", "true");
      link.removeAttribute("href");
      copy.disabled = true;
      copy.removeAttribute("data-url");
      fileBox.classList.add("empty");
      label.textContent = "暂未配置下载地址";
      meta.textContent = "管理员可在 download.json 中填写";
      return;
    }

    const name = fileName(url) || url;
    const version = versionOf(name);

    link.href = url;
    link.classList.remove("disabled");
    link.removeAttribute("aria-disabled");
    copy.disabled = false;
    copy.dataset.url = url;
    fileBox.classList.remove("empty");
    label.textContent = name;
    meta.textContent = version
      ? "版本 " + version + " · 点击按钮开始下载"
      : "点击按钮开始下载";
  }

  function copyLink(button) {
    const url = button.dataset.url || "";
    if (!url) return;

    const original = button.innerHTML;

    function done() {
      button.innerHTML = "已复制";
      window.setTimeout(function () {
        button.innerHTML = original;
      }, 1500);
    }

    function fail() {
      button.innerHTML = "复制失败";
      window.setTimeout(function () {
        button.innerHTML = original;
      }, 1500);
    }

    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(url).then(done).catch(fail);
      return;
    }

    const area = document.createElement("textarea");
    area.value = url;
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();

    try {
      document.execCommand("copy");
      done();
    } catch (error) {
      fail();
    }

    document.body.removeChild(area);
  }

  const latestCopy = document.getElementById("latest-copy");
  const oldCopy = document.getElementById("old-copy");

  if (latestCopy) {
    latestCopy.addEventListener("click", function () {
      copyLink(latestCopy);
    });
  }

  if (oldCopy) {
    oldCopy.addEventListener("click", function () {
      copyLink(oldCopy);
    });
  }

  async function load() {
    try {
      const response = await fetch("download.json?t=" + Date.now(), {
        cache: "no-store"
      });

      if (!response.ok) throw new Error("HTTP " + response.status);

      const data = await response.json();
      if (!data || typeof data !== "object") throw new Error("JSON 格式不正确");

      const latestUrl = (data.lasted || data.latest || "").trim();
      const oldUrl = (data.old || "").trim();

      applyCard("latest", latestUrl);
      applyCard("old", oldUrl);

      setStatus(
        latestUrl || oldUrl ? "ok" : "",
        latestUrl || oldUrl
          ? "download.json 读取成功"
          : "download.json 已读取，但还没有配置下载地址"
      );
    } catch (error) {
      setStatus("err", "读取 download.json 失败：" + error.message);
      applyCard("latest", "");
      applyCard("old", "");

      if (hint) {
        const box = hint.querySelector("div");
        if (box) {
          if (window.location.protocol === "file:") {
            box.innerHTML =
              "当前页面是通过 <code>file://</code> 直接打开的，浏览器通常会拦截本地 JSON 请求。" +
              "请在 <code>html</code> 目录运行本地服务器（例如 <code>python -m http.server 8080</code>），" +
              "或部署到网站后再访问。";
          } else {
            box.innerHTML =
              "请确认 <code>download.json</code> 与页面在同一目录，且内容是合法 JSON。" +
              "文件格式示例：<code>{\"lasted\":\"...\",\"old\":\"...\"}</code>。";
          }
        }
      }
    }
  }

  load();
})();
