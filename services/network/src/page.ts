// The only HTML the backend serves: signing in with Steam, and confirming one remote command. No scripts, no other
// site's assets. Every value that isn't a fixed sentence goes through escape().

export type Screen =
  | { state: "consent"; title: string; code: string; steamId: string; lines: [string, string][]; warning: string; action: string; csrf: string; button: string; steam: boolean }
  | { state: "confirm"; what: string; lines: [string, string][]; action: string; csrf: string; danger: boolean }
  | { state: "done"; title: string; message: string }
  | { state: "failed"; message: string };

function escape(text: string): string {
  return text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
}

const style = `
:root{color-scheme:dark;--text:#f0f1f3;--muted:#a9adb6;--line:rgb(255 255 255 / 8%);--accent:#60ff80;--danger:#ff6e60}
*{box-sizing:border-box}
body{margin:0;padding:16px;min-height:100vh;display:grid;place-items:center;color:var(--text);font:14px/1.5 "Segoe UI",system-ui,sans-serif;background:#0c0d10}
main{width:min(100%,460px);background:#14161a;border:1px solid rgb(255 255 255 / 12%);border-radius:8px;overflow-wrap:anywhere}
header{padding:12px 24px;border-bottom:1px solid var(--line);font:700 13px/1.4 ui-monospace,Consolas,monospace;letter-spacing:.2em}
section{padding:24px}
h1{margin:0;font-size:18px;line-height:1.4}
p{margin:6px 0 0;color:var(--muted)}
.code{margin:20px 0 12px;background:rgb(0 0 0 / 25%);border:1px solid var(--line);border-radius:6px;text-align:center;padding:16px 0;font:600 34px/1.25 ui-monospace,Consolas,monospace;letter-spacing:.3em;text-indent:.3em}
dl{margin:16px 0 0;font-size:13px}
dl>div{display:flex;justify-content:space-between;flex-wrap:wrap;gap:4px 12px;padding:7px 0}
dl>div+div{border-top:1px solid var(--line)}
dt{color:var(--muted)}dd{margin:0;text-align:right}
footer{border-top:1px solid var(--line);padding:16px 24px;background:rgb(0 0 0 / 22%)}
button{width:100%;min-height:42px;border:0;border-radius:4px;background:var(--accent);color:#121316;font:inherit;font-weight:650;cursor:pointer}
button.danger{background:var(--danger)}
button:hover{filter:brightness(1.12)}button:focus-visible{outline:2px solid var(--text);outline-offset:3px}
small{display:block;text-align:center;margin-top:10px;font-size:12px;color:var(--muted)}
`;

const rows = (lines: [string, string][]) => `<dl>${lines.map(([name, value]) => `<div><dt>${escape(name)}</dt><dd>${escape(value)}</dd></div>`).join("")}</dl>`;

const form = (action: string, csrf: string, button: string, danger: boolean) =>
  `<form action="${escape(action)}" method="post"><input type="hidden" name="csrf" value="${escape(csrf)}"><button type="submit"${danger ? ' class="danger"' : ""}>${escape(button)}</button></form>`;

function body(screen: Screen): string {
  switch (screen.state) {
    case "consent":
      return `<section><h1>${escape(screen.title)}</h1><p>Check that this code is the one in the game.</p><div class="code">${escape(screen.code)}</div>${rows([...screen.lines, ["Steam ID", screen.steamId]])}
<p>${escape(screen.warning)}</p></section>
<footer>${form(screen.action, screen.csrf, screen.button, false)}${screen.steam ? "<small>Only enter your Steam password on steamcommunity.com.</small>" : ""}</footer>`;
    case "confirm":
      return `<section><h1>${escape(screen.what)}</h1><p>You asked for this in the game. It runs only once you confirm it here.</p>${rows(screen.lines)}</section>
<footer>${form(screen.action, screen.csrf, "Confirm", screen.danger)}<small>If you didn't ask for this, close the page. Nothing happens then.</small></footer>`;
    case "done":
      return `<section><h1>${escape(screen.title)}</h1><p>${escape(screen.message)}</p></section>`;
    case "failed":
      return `<section><h1>That didn't work</h1><p>${escape(screen.message)}</p></section>`;
  }
}

export function page(screen: Screen, status: number, cookies: string[] = []): Response {
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex"><title>Superuser network</title><style>${style}</style></head><body><main><header>SUPERUSER NETWORK</header>${body(screen)}</main></body></html>`;
  const response = new Response(html, {
    status,
    headers: {
      "content-type": "text/html; charset=utf-8",
      "cache-control": "no-store",
      "x-content-type-options": "nosniff",
      "x-frame-options": "DENY",
      "referrer-policy": "same-origin",
      "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'self' https://steamcommunity.com",
    },
  });
  for (const cookie of cookies) response.headers.append("set-cookie", cookie);
  return response;
}
