const DEFAULT_API_ORIGIN = "https://khabarwa.runasp.net";

const SEO_PROXY_PATHS = new Set(["/robots.txt", "/sitemap.xml", "/news-sitemap.xml"]);

function isStaticAssetPath(pathname) {
  return (
    pathname.startsWith("/_framework/") ||
    pathname.startsWith("/css/") ||
    pathname.startsWith("/js/") ||
    pathname.startsWith("/brand/") ||
    pathname.startsWith("/geo/") ||
    pathname === "/ads.txt" ||
    pathname === "/appsettings.json" ||
    pathname === "/favicon.ico"
  );
}

function isSeoRoute(pathname) {
  if (pathname === "/") return true;
  const exactRoutes = new Set([
    "/latest",
    "/breaking",
    "/trending",
    "/local-news",
    "/search",
    "/about",
    "/editorial-policy",
    "/privacy-policy",
    "/terms",
    "/corrections-policy",
    "/grievance-policy",
    "/contact"
  ]);
  if (exactRoutes.has(pathname)) return true;
  return (
    pathname.startsWith("/news/") ||
    pathname.startsWith("/category/") ||
    pathname.startsWith("/district/") ||
    pathname.startsWith("/state/") ||
    pathname.startsWith("/subdivision/") ||
    pathname.startsWith("/block/")
  );
}

function replaceBetween(source, startMarker, endMarker, replacement) {
  const start = source.indexOf(startMarker);
  const end = source.indexOf(endMarker);
  if (start === -1 || end === -1 || end < start) return source;
  return source.slice(0, start) + replacement + source.slice(end + endMarker.length);
}

async function resolveApiOrigin(env, url) {
  if (env && typeof env.KHABARWA_API_ORIGIN === "string" && env.KHABARWA_API_ORIGIN.startsWith("https://")) {
    return env.KHABARWA_API_ORIGIN.replace(/\/+$/, "");
  }
  try {
    const res = await env.ASSETS.fetch(new Request(new URL("/appsettings.json", url), { method: "GET" }));
    if (res.ok) {
      const cfg = await res.json();
      const configured = cfg?.HttpsApiBaseUrl || cfg?.ApiBaseUrl;
      if (typeof configured === "string" && configured.startsWith("https://")) {
        return configured.replace(/\/+$/, "");
      }
    }
  } catch {
    // Fall back to default API origin.
  }
  return DEFAULT_API_ORIGIN;
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const pathname = url.pathname;

    if (request.method !== "GET" && request.method !== "HEAD") {
      return env.ASSETS.fetch(request);
    }

    if (isStaticAssetPath(pathname)) {
      return env.ASSETS.fetch(request);
    }

    if (
      SEO_PROXY_PATHS.has(pathname) ||
      /^\/sitemaps\/articles-[0-9]+\.xml$/.test(pathname) ||
      pathname.startsWith("/api/v1/media/")
    ) {
      const apiOrigin = await resolveApiOrigin(env, url);
      const upstream = await fetch(`${apiOrigin}${pathname}${url.search}`, {
        method: request.method,
        headers: { Accept: request.headers.get("Accept") || "*/*" }
      });
      const headers = new Headers(upstream.headers);
      if (upstream.ok) {
        headers.set("Cache-Control", pathname.startsWith("/api/v1/media/") ? "public, max-age=600" : "public, max-age=120");
      }
      return new Response(request.method === "HEAD" ? null : upstream.body, {
        status: upstream.status,
        headers
      });
    }

    if (!isSeoRoute(pathname)) {
      return env.ASSETS.fetch(request);
    }

    const apiOrigin = await resolveApiOrigin(env, url);
    const [shellRes, seoRes] = await Promise.all([
      env.ASSETS.fetch(new Request(new URL("/", url), { method: "GET" })),
      fetch(`${apiOrigin}/api/v1/seo/render?path=${encodeURIComponent(pathname + url.search)}`, {
        headers: { Accept: "application/json" },
        signal: AbortSignal.timeout(4500)
      }).catch(() => null)
    ]);

    let html = await shellRes.text();
    let statusCode = 200;

    if (seoRes && seoRes.ok) {
      try {
        const seo = await seoRes.json();
        if (seo && typeof seo.head === "string" && typeof seo.body === "string") {
          html = replaceBetween(html, "<!-- SEO_HEAD_START -->", "<!-- SEO_HEAD_END -->", seo.head);
          html = replaceBetween(html, "<!-- SEO_BODY_START -->", "<!-- SEO_BODY_END -->", seo.body);
          if (seo.statusCode === 404 || seo.statusCode === 400) statusCode = seo.statusCode;
        }
      } catch {
        html = html.replace('<meta name="robots" content="noindex,follow">', '<meta name="robots" content="index,follow">');
      }
    } else {
      html = html.replace('<meta name="robots" content="noindex,follow">', '<meta name="robots" content="index,follow">');
    }

    return new Response(request.method === "HEAD" ? null : html, {
      status: statusCode,
      headers: {
        "content-type": "text/html; charset=utf-8",
        "cache-control": statusCode === 200 ? "public, max-age=60" : "no-store"
      }
    });
  }
};
