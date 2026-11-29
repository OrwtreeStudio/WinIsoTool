/* =========================================================
   示例库页
   - 场景卡片分类筛选
   - 交互式命令生成器
   ========================================================= */

(function () {
  "use strict";

  /* ---------- 场景筛选 ---------- */

  const filterBar = document.getElementById("scenario-filter");
  const scenarioGrid = document.getElementById("scenario-grid");

  if (filterBar && scenarioGrid) {
    const buttons = filterBar.querySelectorAll(".filter-btn");
    const cards = scenarioGrid.querySelectorAll(".scenario");

    filterBar.addEventListener("click", function (event) {
      const button = event.target.closest(".filter-btn");
      if (!button) return;

      const filter = button.getAttribute("data-filter");

      buttons.forEach(function (item) {
        item.classList.toggle("active", item === button);
      });

      cards.forEach(function (card) {
        const match = filter === "all" || card.getAttribute("data-cat") === filter;
        card.classList.toggle("hidden", !match);
      });
    });
  }

  /* ---------- 命令生成器 ---------- */

  const form = document.getElementById("builder-form");
  if (!form) return;

  const modeSelect = document.getElementById("b-mode");
  const isoInput = document.getElementById("b-iso");
  const secondWrap = document.getElementById("b-second-wrap");
  const secondInput = document.getElementById("b-second");

  const windowsGroup = document.getElementById("b-windows-group");
  const linuxGroup = document.getElementById("b-linux-group");
  const wfirstWrap = document.getElementById("b-wfirst-wrap");

  const indexInput = document.getElementById("b-index");
  const computerInput = document.getElementById("b-computer");
  const accountInput = document.getElementById("b-account");
  const passwordInput = document.getElementById("b-password");
  const diskInput = document.getElementById("b-disk");
  const productInput = document.getElementById("b-productname");
  const oobeCheck = document.getElementById("b-oobe");
  const updateCheck = document.getElementById("b-disableupdate");
  const keepCheck = document.getElementById("b-keepwork");
  const wfirstCheck = document.getElementById("b-wfirst");

  const hostnameInput = document.getElementById("b-hostname");
  const linuxUserInput = document.getElementById("b-luser");
  const linuxPasswordInput = document.getElementById("b-lpassword");
  const packagesInput = document.getElementById("b-packages");

  const preview = document.getElementById("b-preview");
  const hint = document.getElementById("b-hint");
  const copyButton = document.getElementById("b-copy");
  const resetButton = document.getElementById("b-reset");

  const DEFAULTS = {
    mode: "windows",
    iso: "D:\\Win11.iso",
    second: "D:\\Win10.iso",
    index: "1",
    computer: "",
    account: "User",
    password: "",
    disk: "",
    productname: "",
    oobe: true,
    disableupdate: false,
    keepwork: false,
    wfirst: false,
    hostname: "devbox",
    luser: "dev",
    lpassword: "123456",
    packages: "vim htop curl git"
  };

  function valueOf(input) {
    return input ? input.value.trim() : "";
  }

  function quote(value) {
    if (value === "") return "";
    if (/^[A-Za-z0-9_\\\/:.@%+=-]+$/.test(value)) return value;
    return '"' + value.replace(/"/g, '""') + '"';
  }

  function escapeHtml(text) {
    return text
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function buildTokens() {
    const mode = modeSelect.value;
    const tokens = [];

    function push(type, text) {
      if (text === "" || text === null || typeof text === "undefined") return;
      tokens.push({ type: type, text: String(text) });
    }

    push("name", "WinIsoTool.exe");
    push("str", quote(valueOf(isoInput)));

    const secondIso = valueOf(secondInput);

    if ((mode === "merge" || mode === "mixed") && secondIso) {
      push("flag", "--second-iso");
      push("str", quote(secondIso));
    }

    if (mode === "merge") push("flag", "--merge");

    if (mode === "mixed" && wfirstCheck && wfirstCheck.checked) {
      push("flag", "--windows-first");
    }

    if (mode !== "linux") {
      if (oobeCheck && oobeCheck.checked) push("flag", "--unlockoobe");

      const index = valueOf(indexInput);
      if (index && index !== "1") {
        push("flag", "--index");
        push("str", index);
      }

      if (valueOf(accountInput)) {
        push("flag", "--account");
        push("str", quote(valueOf(accountInput)));
      }

      if (valueOf(passwordInput)) {
        push("flag", "--password");
        push("str", quote(valueOf(passwordInput)));
      }

      if (valueOf(computerInput)) {
        push("flag", "--computer-name");
        push("str", quote(valueOf(computerInput)));
      }

      if (valueOf(diskInput)) {
        push("flag", "--disk");
        push("str", quote(valueOf(diskInput)));
      }

      if (valueOf(productInput)) {
        push("flag", "--productname");
        push("str", quote(valueOf(productInput)));
      }

      if (updateCheck && updateCheck.checked) push("flag", "--disableupdate");
    }

    if (mode === "linux" || mode === "mixed") {
      if (valueOf(packagesInput)) {
        push("flag", "--linux-packages");
        push("str", quote(valueOf(packagesInput)));
      }
      if (valueOf(hostnameInput)) {
        push("flag", "--linux-hostname");
        push("str", quote(valueOf(hostnameInput)));
      }
      if (valueOf(linuxUserInput)) {
        push("flag", "--linux-user");
        push("str", quote(valueOf(linuxUserInput)));
      }
      if (valueOf(linuxPasswordInput)) {
        push("flag", "--linux-password");
        push("str", quote(valueOf(linuxPasswordInput)));
      }
    }

    if (keepCheck && keepCheck.checked) push("flag", "--keep-work");

    return tokens;
  }

  function renderPreview(tokens) {
    let html = "";
    let first = true;

    tokens.forEach(function (token) {
      const cls =
        token.type === "name"
          ? "cmd-name"
          : token.type === "flag"
            ? "cmd-flag"
            : "cmd-str";

      const text = escapeHtml(token.text);

      if (token.type === "flag" && !first) {
        html += "\n  " + '<span class="' + cls + '">' + text + "</span>";
      } else {
        html += (first ? "" : " ") + '<span class="' + cls + '">' + text + "</span>";
      }

      first = false;
    });

    if (!html) html = '<span class="cmd-comment">请先填写 ISO 路径</span>';
    preview.innerHTML = html;
  }

  function renderHint(tokens) {
    const mode = modeSelect.value;
    const secondIso = valueOf(secondInput);

    if ((mode === "merge" || mode === "mixed") && !secondIso) {
      hint.textContent = "请先填写第二个 ISO 的路径。";
      return;
    }

    if (mode === "windows") {
      hint.textContent = "将解压 ISO、写入 autounattend.xml，并重新打包为 -custom.iso。";
      return;
    }

    if (mode === "linux") {
      hint.textContent = "生成 autoinstall / preseed 配置，不会重新打包 ISO。";
      return;
    }

    if (mode === "merge") {
      hint.textContent = "需要管理员权限；用 DISM 把第二个 ISO 的映像追加到第一个，输出 -merged.iso。";
      return;
    }

    hint.textContent = wfirstCheck && wfirstCheck.checked
      ? "依次处理两个镜像：先 Windows，后 Linux。"
      : "依次处理两个镜像：默认先 Linux，后 Windows。";
  }

  function refreshLayout() {
    const mode = modeSelect.value;
    const hasSecond = mode === "merge" || mode === "mixed";
    const hasWindows = mode !== "linux";
    const hasLinux = mode === "linux" || mode === "mixed";

    secondWrap.hidden = !hasSecond;
    windowsGroup.hidden = !hasWindows;
    linuxGroup.hidden = !hasLinux;
    wfirstWrap.hidden = mode !== "mixed";

    if (mode === "linux") {
      isoInput.value = isoInput.value.indexOf("ubuntu") !== -1
        ? isoInput.value
        : "D:\\ubuntu.iso";
    } else if (mode === "merge" || mode === "windows") {
      if (isoInput.value.indexOf("ubuntu") !== -1) isoInput.value = "D:\\Win11.iso";
      if (!secondInput.value) secondInput.value = DEFAULTS.second;
    }
  }

  function update() {
    refreshLayout();
    const tokens = buildTokens();
    renderPreview(tokens);
    renderHint(tokens);
    copyButton.dataset.command = tokens.map(function (token) {
      return token.text;
    }).join(" ");
  }

  form.addEventListener("input", update);
  form.addEventListener("change", update);

  copyButton.addEventListener("click", function () {
    const command = copyButton.dataset.command || "";
    const original = copyButton.innerHTML;

    function done() {
      copyButton.classList.add("copied");
      copyButton.innerHTML = "已复制";
      window.setTimeout(function () {
        copyButton.classList.remove("copied");
        copyButton.innerHTML = original;
      }, 1600);
    }

    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(command).then(done).catch(function () {
        copyButton.innerHTML = "复制失败";
      });
    } else {
      const area = document.createElement("textarea");
      area.value = command;
      area.style.position = "fixed";
      area.style.opacity = "0";
      document.body.appendChild(area);
      area.select();
      try {
        document.execCommand("copy");
        done();
      } catch (error) {
        copyButton.innerHTML = "复制失败";
      }
      document.body.removeChild(area);
    }
  });

  resetButton.addEventListener("click", function () {
    modeSelect.value = DEFAULTS.mode;
    isoInput.value = DEFAULTS.iso;
    secondInput.value = DEFAULTS.second;
    indexInput.value = DEFAULTS.index;
    computerInput.value = DEFAULTS.computer;
    accountInput.value = DEFAULTS.account;
    passwordInput.value = DEFAULTS.password;
    diskInput.value = DEFAULTS.disk;
    productInput.value = DEFAULTS.productname;
    oobeCheck.checked = DEFAULTS.oobe;
    updateCheck.checked = DEFAULTS.disableupdate;
    keepCheck.checked = DEFAULTS.keepwork;
    wfirstCheck.checked = DEFAULTS.wfirst;
    hostnameInput.value = DEFAULTS.hostname;
    linuxUserInput.value = DEFAULTS.luser;
    linuxPasswordInput.value = DEFAULTS.lpassword;
    packagesInput.value = DEFAULTS.packages;
    update();
  });

  update();
})();
