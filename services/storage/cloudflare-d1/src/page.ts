// The start page: the service is running, the address to paste into Superuser, and whether an access key is set.
// Nothing else: never the key, nothing about the records, and it never reads the database.

import { findKey } from "./key";

function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
}

/** The start page at `url`. */
export function page(url: URL, env: { ACCESS_KEY?: string }): Response {
  const headers = {
    "content-type": "text/html; charset=utf-8",
    "cache-control": "no-store",
    "referrer-policy": "no-referrer",
    "x-robots-tag": "noindex",
    // Nothing but this page's own style; never inside another site's frame
    "content-security-policy": "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'",
    "x-content-type-options": "nosniff",
  };
  const address = escapeHtml(url.origin + url.pathname.replace(/\/+$/, ""));
  const key =
    findKey(env) !== null
      ? "<p>An access key is set.</p>"
      : `<p>The <code>ACCESS_KEY</code> secret is missing or is not 32 to 128 letters, digits and - . _ ~ + / =, so every request is refused.
Set it in the Cloudflare dashboard: this Worker, then Settings, then Variables and Secrets.</p>`;
  const html = `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>Superuser storage</title>
<style>body{font:16px/1.5 system-ui,sans-serif;max-width:40rem;margin:3rem auto;padding:0 1rem}code{background:#eee;padding:.1rem .3rem;word-break:break-all}</style>
</head>
<body>
<h1>Superuser storage</h1>
<p>This storage service is running.</p>
<p>The address to paste into Superuser:</p>
<p><code>${address}</code></p>
${key}
</body>
</html>
`;
  return new Response(html, { headers });
}
