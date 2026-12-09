//ログイン画面の処理。見た目は login.html で変える (このファイルは通常触らない)
(function () {
  "use strict";

  //画面の文言 (既定は日本語。login.html で window.loginTexts を定義すると上書きできる)
  const texts = Object.assign({
    loginFailed: "ログインに失敗しました",
    enterCode: "認証コードを入力してください",
    invalidCode: "認証コードが正しくありません",
    codeExpired: "認証コードの有効期限が切れました。もう一度ログインしてください",
    sendFailed: "認証コードのメールを送れませんでした。管理者に連絡してください",
    locked: "ログインの失敗が続いたため、しばらくログインできません。時間をおいてやり直してください",
    loginWith: "{0} でログイン",
    errors: {
      remote_failure: "ログインが中断されたか、失敗しました",
      invalid_claims: "アカウントを確認できませんでした",
      guest_not_allowed: "ゲストアカウントは使えません",
      domain_not_allowed: "このアカウントのドメインは許可されていません",
      user_not_registered: "このアカウントは登録されていません"
    }
  }, window.loginTexts || {});

  const params = new URLSearchParams(location.search);
  const redirect = sanitizeReturnUrl(params.get("returnUrl"));
  //二要素認証の 2 段階目に持ち越す 1 段階目の入力
  let pending = null;
  let passwordEnabled = true;
  //プリザンターのログイン ID とパスワードでのログイン (サーバーの PleasanterLogin)。2 段階目も同じ宛先に送る
  let pleasanterEnabled = false;
  let pendingUrl = null;
  let providerCount = 0;

  const el = id => document.getElementById(id);
  const show = (id, visible) => { const e = el(id); if (e) e.style.display = visible ? "" : "none"; };

  if (window.__blazorStarted) location.reload();

  //外部 IdP ログインに失敗したときサーバーが ?error= に付けて戻す理由コード
  const error = params.get("error");
  if (error) showError(texts.errors[error] ?? texts.loginFailed);

  (async function init() {
    let options = null;
    try {
      const res = await fetch("/api/account/login_options", { credentials: "include", cache: "no-store" });
      if (res.ok) options = await res.json();
    } catch { }
    options = options || {};
    passwordEnabled = options.password ?? options.Password ?? true;
    const providers = options.providers ?? options.Providers ?? [];
    providerCount = providers.length;
    pleasanterEnabled = options.pleasanterLogin ?? options.PleasanterLogin ?? false;
    show("LoginForm", passwordEnabled || pleasanterEnabled);
    show("LoginTarget", passwordEnabled && pleasanterEnabled);

    //パスワードログイン無効で IdP が 1 つなら画面を出さずに即遷移 (エラー表示中は止まるのでループしない)
    if (!passwordEnabled && !pleasanterEnabled && providers.length === 1 && !error) {
      location.replace(providerUrl(providers[0]));
      return;
    }

    const container = el("Providers");
    for (const p of providers) {
      const b = document.createElement("button");
      b.type = "button";
      b.className = "btn btn-outline-primary";
      b.textContent = texts.loginWith.replace("{0}", p.displayName ?? p.DisplayName ?? p.name ?? p.Name);
      //「ログイン状態を保持する」は外部 IdP にも効かせるので、押した時点の状態で URL を組む
      b.addEventListener("click", () => { location.href = providerUrl(p); });
      container.appendChild(b);
    }
    show("ProviderDivider", (passwordEnabled || pleasanterEnabled) && providers.length > 0);
    show("Options", passwordEnabled || providers.length > 0);
    document.body.classList.add("ready");
  })();

  function providerUrl(p) {
    const name = p.name ?? p.Name;
    const persistent = el("IsPersistent")?.checked ? "&persistent=true" : "";
    return `/api/account/login/${encodeURIComponent(name)}?returnUrl=${encodeURIComponent(redirect)}${persistent}`;
  }

  el("LoginForm").addEventListener("submit", async (e) => {
    e.preventDefault();
    const id = el("Id").value;
    const password = el("Password").value;
    const isPersistent = el("IsPersistent").checked;
    if (!id || !password) { showError(); return; }

    const btn = el("LoginButton");
    btn.disabled = true;
    hideError();
    try {
      const url = loginUrl();
      const res = await postLogin(url, { Id: id, Password: password, IsPersistent: isPersistent });
      if (res.status === 429) { showError(texts.locked); return; }
      if (!res.ok) { showError(); return; }

      //二要素認証が有効なら status が setup / totp (認証アプリ) か email (メール) か code (プリザンターの認証コード) で返り、まだサインインしていない
      const j = await readJson(res);
      const status = j?.status ?? j?.Status ?? "ok";
      if (status === "setup" || status === "totp" || status === "email" || status === "code") {
        pending = { Id: id, Password: password, IsPersistent: isPersistent };
        pendingUrl = url;
        if (status === "setup") {
          el("QrImage").src = "data:image/png;base64," + (j?.qrPngBase64 ?? j?.QrPngBase64 ?? "");
          el("SecretText").textContent = j?.secret ?? j?.Secret ?? "";
        }
        if (status === "email") el("EmailAddress").textContent = j?.maskedEmail ?? j?.MaskedEmail ?? "";
        showTotp(status);
        return;
      }
      if (status === "send_failed") { showError(texts.sendFailed); return; }
      if (status === "not_registered") { showError(texts.errors.user_not_registered); return; }
      if (status !== "ok") { showError(); return; }
      await enterApp();
    } catch {
      showError();
    } finally {
      btn.disabled = false;
    }
  });

  el("TotpForm").addEventListener("submit", async (e) => {
    e.preventDefault();
    if (!pending) { backToLogin(); return; }
    const code = el("TotpCode").value.trim();
    if (!code) { showError(texts.enterCode); return; }

    const btn = el("VerifyButton");
    btn.disabled = true;
    hideError();
    try {
      const res = await postLogin(pendingUrl, { ...pending, TwoFactorCode: code });
      if (res.status === 429) { showError(texts.locked); return; }
      if (!res.ok) { showError(); return; }
      const j = await readJson(res);
      const status = j?.status ?? j?.Status ?? "ok";
      if (status === "send_failed") { showError(texts.sendFailed); return; }
      if (status === "code_expired") { backToLogin(); showError(texts.codeExpired); return; }
      if (status === "not_registered") { backToLogin(); showError(texts.errors.user_not_registered); return; }
      if (status !== "ok") { showError(texts.invalidCode); return; }
      await enterApp();
    } catch {
      showError();
    } finally {
      btn.disabled = false;
    }
  });

  el("BackButton").addEventListener("click", backToLogin);

  //ログイン先: プリザンター (PleasanterLogin が有効で、このアプリの ID/パスワードが無効か「プリザンターの ID」を選んでいる) かこのアプリ
  function loginUrl() {
    const pleasanter = pleasanterEnabled && (!passwordEnabled || el("TargetPleasanter").checked);
    return pleasanter ? "/api/account/pleasanter_login" : "/api/account/login";
  }
  async function postLogin(url, body) {
    const token = await getAntiforgeryToken();
    return await fetch(url, {
      method: "POST",
      headers: { "Content-Type": "application/json", "X-ANTIFORGERY-TOKEN": token },
      body: JSON.stringify(body),
      credentials: "include",
      cache: "no-store"
    });
  }
  async function readJson(res) {
    try { return await res.json(); } catch { return null; }
  }
  //サインイン後: Cookie でユーザーが取れることを確かめてからアプリへ
  async function enterApp() {
    const me = await fetch("/api/account/current_user", { credentials: "include", cache: "no-store" });
    if (me.ok) {
      const j = await me.json();
      const uid = (j?.value ?? j?.Value ?? "").trim();
      if (uid) { location.href = redirect === "" ? "/" : redirect; return; }
    }
    showError();
  }
  //kind: setup (認証アプリの登録) / totp (認証アプリのコード) / email (メールのコード) / code (プリザンターの認証コード)
  function showTotp(kind) {
    show("LoginForm", false);
    show("ProviderDivider", false);
    show("Providers", false);
    show("Options", false);
    show("TotpForm", true);
    show("TotpSetup", kind === "setup");
    show("TotpPrompt", kind === "totp");
    show("EmailPrompt", kind === "email");
    show("CodePrompt", kind === "code");
    //プリザンターの認証コードは桁数と文字の種類がプリザンターの設定で決まる (メールのコードは既定 8 桁) ので、6 桁の数字に絞らない
    const input = el("TotpCode");
    if (kind === "code") {
      for (const name of ["maxlength", "pattern", "inputmode"]) input.removeAttribute(name);
    } else {
      input.setAttribute("maxlength", "6");
      input.setAttribute("pattern", "[0-9]*");
      input.setAttribute("inputmode", "numeric");
    }
    el("TotpCode").value = "";
    el("TotpCode").focus();
  }
  function backToLogin() {
    pending = null;
    pendingUrl = null;
    hideError();
    show("TotpForm", false);
    show("LoginForm", passwordEnabled || pleasanterEnabled);
    show("ProviderDivider", (passwordEnabled || pleasanterEnabled) && providerCount > 0);
    show("Providers", true);
    show("Options", passwordEnabled || providerCount > 0);
    el("Password").value = "";
  }
  async function getAntiforgeryToken() {
    try { await fetch("/api/account/antiforgery", { credentials: "include", cache: "no-store" }); } catch { }
    return document.cookie.split("; ").find(x => x.startsWith("X-ANTIFORGERY-TOKEN="))?.split("=")[1] ?? "";
  }
  function showError(message) {
    const e = el("ErrorMessage");
    e.textContent = message ?? texts.loginFailed;
    e.style.display = "block";
  }
  function hideError() {
    el("ErrorMessage").style.display = "none";
  }
  function sanitizeReturnUrl(u) {
    if (!u || !u.startsWith("/") || u.startsWith("//") || u.startsWith("/\\")) return "/";
    if (/[\x00-\x1f\x7f]/.test(u)) return "/";
    return u;
  }
})();
