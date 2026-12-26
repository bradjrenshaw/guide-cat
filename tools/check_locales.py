"""Check the translated locale files against English (assets/locale/en/*.json).

For every other language folder under assets/locale, and every table (ui.json: the mod's own words;
art.json: picture descriptions, reported as one line while a language has none):
  - the file is valid JSON of string -> string;
  - every English key is there (a missing one is spoken in English, which is allowed but reported);
  - every string uses exactly the {placeholders} its English string uses;
  - keys English doesn't have are listed. Expected ones: "_you" / "_at_you" variants of a sentence
    (see Loc.Variant), "ordinal.exact.N", and extra "key.*" names.

usage: python tools/check_locales.py      exit code 1 when a placeholder is wrong or a file is broken
"""
import io
import json
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "assets", "locale")
HOLE = re.compile(r"\{([A-Za-z_][A-Za-z0-9_]*)\}")


def load(lang, name):
    with io.open(os.path.join(ROOT, lang, name), encoding="utf-8-sig") as f:
        return json.load(f)


def base_of(key, english):
    """The English key a translation-only key is a variant of, or None."""
    for suffix in ("_at_you", "_you"):
        if key.endswith(suffix) and key[: -len(suffix)] in english:
            return key[: -len(suffix)]
    return None


def main():
    return 1 if sum(check(n) for n in sorted(os.listdir(os.path.join(ROOT, "en"))) if n.endswith(".json")) else 0


def check(name):
    english = load("en", name)
    bad = 0
    print("%s: en has %d strings" % (name, len(english)))
    for lang in sorted(os.listdir(ROOT)):
        if lang == "en" or not os.path.isdir(os.path.join(ROOT, lang)):
            continue
        if not os.path.isfile(os.path.join(ROOT, lang, name)):
            print("%s: not translated (spoken in English)" % lang)
            continue
        try:
            table = load(lang, name)
        except Exception as e:  # noqa: BLE001
            print("%s: not valid JSON: %s" % (lang, e))
            bad += 1
            continue
        missing = [k for k in english if k not in table]
        extra = [k for k in table if k not in english]
        problems = []
        for key, text in table.items():
            if not isinstance(text, str) or not text.strip():
                problems.append("%s: empty or not text" % key)
                continue
            source = english.get(key)
            if source is None:
                base = base_of(key, english)
                if base is None:
                    continue
                # A "you" variant drops the name of the player it is about, nothing else.
                want, got = set(HOLE.findall(english[base])), set(HOLE.findall(text))
                if not got <= want:
                    problems.append("%s: placeholders %s not in %s (%s)" % (key, sorted(got - want), base, sorted(want)))
                continue
            want, got = sorted(set(HOLE.findall(source))), sorted(set(HOLE.findall(text)))
            if want != got:
                problems.append("%s: placeholders %s, English has %s" % (key, got, want))
        print("%s: %d strings, %d missing, %d extra, %d problems" % (lang, len(table), len(missing), len(extra), len(problems)))
        for k in missing:
            print("  missing: " + k)
        odd = [k for k in extra if base_of(k, english) is None and not k.startswith(("ordinal.exact.", "key."))]
        for k in odd:
            print("  unexpected key: " + k)
        for p in problems:
            print("  PROBLEM " + p)
        bad += len(problems)
    return bad


if __name__ == "__main__":
    sys.exit(main())
