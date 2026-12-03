"""Download numbers for each GitHub release, written as an HTML page with one table per repository.

    python tools/release_stats.py                         # Guide Cat
    python tools/release_stats.py owner/name other/name   # any public repositories
    python tools/release_stats.py --traffic --open        # add page views and clones, then open the page

Release download counts are public, so no login is needed. Set GITHUB_TOKEN (or GH_TOKEN) to lift
GitHub's limit of 60 anonymous requests an hour. --traffic needs a token with push access to the
repository; when none is set it asks the gh command line tool for yours.
"""
import argparse
import datetime
import html
import json
import os
import subprocess
import sys
import urllib.error
import urllib.request
import webbrowser

API = "https://api.github.com"
DEFAULT_REPO = "bradjrenshaw/guide-cat"
USER_AGENT = "release-stats-script"
# Fetched by installers and update checks rather than by people, so its count means something else.
MANIFEST = "loadstone-release.json"


class ApiError(Exception):
    pass


def fetch(url, token):
    """One API call: the decoded JSON and the address of the next page, if any."""
    headers = {
        "Accept": "application/vnd.github+json",
        "X-GitHub-Api-Version": "2022-11-28",
        "User-Agent": USER_AGENT,
    }
    if token:
        headers["Authorization"] = "Bearer " + token
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=30) as r:
            return json.load(r), next_page(r.headers.get("Link", ""))
    except urllib.error.HTTPError as e:
        if e.code == 404:
            raise ApiError("not found (a private repository needs a token)")
        if e.code in (403, 429) and e.headers.get("X-RateLimit-Remaining") == "0":
            raise ApiError("GitHub's request limit is used up; set GITHUB_TOKEN or try again in an hour")
        if e.code in (401, 403):
            raise ApiError("GitHub refused the request (HTTP %d); the token may lack access" % e.code)
        raise ApiError("HTTP %d from GitHub" % e.code)
    except urllib.error.URLError as e:
        raise ApiError("could not reach GitHub: %s" % e.reason)


def next_page(link_header):
    for part in link_header.split(","):
        if 'rel="next"' in part:
            return part[part.index("<") + 1:part.index(">")]
    return None


def fetch_all(path, token):
    items, url = [], API + path + "?per_page=100"
    while url:
        page, url = fetch(url, token)
        items.extend(page)
    return items


def gh_token():
    try:
        out = subprocess.run(["gh", "auth", "token"], capture_output=True, text=True, timeout=15)
    except (OSError, subprocess.TimeoutExpired):
        return None
    return out.stdout.strip() or None if out.returncode == 0 else None


def parse_time(text):
    return datetime.datetime.strptime(text, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=datetime.timezone.utc)


def collect(repo, token, traffic, now):
    """Everything the page shows for one repository."""
    releases = []
    for r in fetch_all("/repos/%s/releases" % repo, token):
        if r.get("draft"):
            continue
        published = parse_time(r["published_at"])
        releases.append({
            "tag": r["tag_name"],
            "name": r.get("name") or r["tag_name"],
            "url": r["html_url"],
            "prerelease": bool(r.get("prerelease")),
            "published": published,
            "days": (now - published).total_seconds() / 86400,
            "assets": {a["name"]: a["download_count"] for a in r.get("assets", [])},
        })
    releases.sort(key=lambda r: r["published"], reverse=True)

    # Columns: every asset name seen, in the order the newest release lists them, the manifest last.
    columns = []
    for r in releases:
        for name in r["assets"]:
            if name not in columns:
                columns.append(name)
    columns.sort(key=lambda name: name == MANIFEST)

    data = {"repo": repo, "releases": releases, "columns": columns, "traffic": None, "traffic_error": None}
    if traffic:
        try:
            base = API + "/repos/%s/traffic/" % repo
            data["traffic"] = {
                "views": fetch(base + "views", token)[0],
                "clones": fetch(base + "clones", token)[0],
                "referrers": fetch(base + "popular/referrers", token)[0],
            }
        except ApiError as e:
            data["traffic_error"] = str(e)
    return data


def esc(value):
    return html.escape(str(value), quote=True)


def num(n):
    return "{:,}".format(n)


def render_repo(data):
    repo, releases, columns = data["repo"], data["releases"], data["columns"]
    out = ['<section>', '<h2><a href="https://github.com/%s">%s</a></h2>' % (esc(repo), esc(repo))]
    if not releases:
        out.append("<p>No published releases.</p>")
    else:
        out.append("<table>")
        out.append("<caption>Downloads of each file, by release, newest first</caption>")
        out.append("<thead><tr>")
        for heading in ["Release", "Published (UTC)", "Days out"] + columns:
            out.append('<th scope="col">%s</th>' % esc(heading))
        out.append("</tr></thead>")
        out.append("<tbody>")
        for r in releases:
            label = esc(r["tag"]) + (" (pre-release)" if r["prerelease"] else "")
            out.append("<tr>")
            out.append('<th scope="row"><a href="%s">%s</a></th>' % (esc(r["url"]), label))
            out.append("<td>%s</td>" % r["published"].strftime("%Y-%m-%d %H:%M"))
            out.append('<td class="n">%.1f</td>' % r["days"])
            for name in columns:
                out.append('<td class="n">%s</td>' % (num(r["assets"][name]) if name in r["assets"] else "none"))
            out.append("</tr>")
        out.append("</tbody>")
        out.append("<tfoot><tr>")
        out.append('<th scope="row">All releases</th><td></td><td></td>')
        for name in columns:
            out.append('<td class="n">%s</td>' % num(sum(r["assets"].get(name, 0) for r in releases)))
        out.append("</tr></tfoot>")
        out.append("</table>")
        if MANIFEST in columns:
            out.append(
                "<p>%s is fetched by installers and by update checks, not by people, so its count "
                "is closer to a count of launches than of downloads.</p>" % esc(MANIFEST))

    if data["traffic_error"]:
        out.append("<p>Traffic not available: %s.</p>" % esc(data["traffic_error"]))
    elif data["traffic"]:
        t = data["traffic"]
        out.append("<table>")
        out.append("<caption>Repository traffic, last 14 days</caption>")
        out.append('<thead><tr><th scope="col">Measure</th><th scope="col">Total</th>'
                   '<th scope="col">Unique visitors</th></tr></thead>')
        out.append("<tbody>")
        for label, key in (("Page views", "views"), ("Git clones", "clones")):
            out.append('<tr><th scope="row">%s</th><td class="n">%s</td><td class="n">%s</td></tr>'
                       % (label, num(t[key].get("count", 0)), num(t[key].get("uniques", 0))))
        out.append("</tbody></table>")
        if t["referrers"]:
            out.append("<table>")
            out.append("<caption>Where visitors came from, last 14 days</caption>")
            out.append('<thead><tr><th scope="col">Site</th><th scope="col">Views</th>'
                       '<th scope="col">Unique visitors</th></tr></thead>')
            out.append("<tbody>")
            for ref in t["referrers"]:
                out.append('<tr><th scope="row">%s</th><td class="n">%s</td><td class="n">%s</td></tr>'
                           % (esc(ref["referrer"]), num(ref["count"]), num(ref["uniques"])))
            out.append("</tbody></table>")
    out.append("</section>")
    return "\n".join(out)


PAGE = """<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Release downloads</title>
<style>
  :root { color-scheme: light dark; }
  body { font: 1rem/1.5 system-ui, sans-serif; margin: 2rem auto; max-width: 60rem; padding: 0 1rem; }
  table { border-collapse: collapse; margin: 1rem 0 1.5rem; }
  caption { text-align: left; font-weight: 600; padding-bottom: 0.4rem; }
  th, td { border: 1px solid; padding: 0.35rem 0.7rem; text-align: left; }
  td.n { text-align: right; font-variant-numeric: tabular-nums; }
  tfoot th, tfoot td { font-weight: 700; }
</style>
</head>
<body>
<main>
<h1>Release downloads</h1>
<p>Generated %(when)s UTC from the GitHub API.</p>
%(body)s
</main>
</body>
</html>
"""


def print_summary(data):
    print(data["repo"])
    for r in data["releases"]:
        counts = ", ".join("%s %s" % (name, num(count)) for name, count in r["assets"].items()) or "no files"
        print("  %s (%.1f days): %s" % (r["tag"], r["days"], counts))
    if not data["releases"]:
        print("  no published releases")
    if data["traffic"]:
        t = data["traffic"]
        print("  last 14 days: %s page views from %s visitors, %s clones from %s cloners" % (
            num(t["views"].get("count", 0)), num(t["views"].get("uniques", 0)),
            num(t["clones"].get("count", 0)), num(t["clones"].get("uniques", 0))))
    elif data["traffic_error"]:
        print("  traffic not available: %s" % data["traffic_error"])


def main():
    parser = argparse.ArgumentParser(description="Write an HTML table of download counts for each GitHub release.")
    parser.add_argument("repos", nargs="*", default=[DEFAULT_REPO], metavar="owner/name",
                        help="repositories to report on (default: %s)" % DEFAULT_REPO)
    parser.add_argument("--out", default="release-stats.html", help="the HTML file to write (default: %(default)s)")
    parser.add_argument("--traffic", action="store_true",
                        help="also show page views, clones and referrers for the last 14 days (needs a token)")
    parser.add_argument("--open", action="store_true", help="open the page in your browser when it is written")
    args = parser.parse_args()

    token = os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN")
    if args.traffic and not token:
        token = gh_token()
        if not token:
            print("--traffic needs a token: set GITHUB_TOKEN, or sign in with gh auth login.", file=sys.stderr)
            return 1

    now = datetime.datetime.now(datetime.timezone.utc)
    sections = []
    for repo in args.repos:
        try:
            data = collect(repo, token, args.traffic, now)
        except ApiError as e:
            print("%s: %s" % (repo, e), file=sys.stderr)
            return 1
        print_summary(data)
        sections.append(render_repo(data))

    out = os.path.abspath(args.out)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write(PAGE % {"when": now.strftime("%Y-%m-%d %H:%M"), "body": "\n".join(sections)})
    print("Wrote " + out)
    if args.open:
        webbrowser.open("file:///" + out.replace("\\", "/"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
