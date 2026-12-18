#!/usr/bin/env python3
"""Checks a translated card text file (hex_carddata_<lang>.xlf) against its English sources and repairs the markup
that machine translation tends to break, so the game's parser and icons keep working:

  * a card link closed with "<a>" instead of "</a>";
  * a keyword tooltip ([url=OnMouseOver(OnCardKeywordMouseOver::Keyword_X);]) whose keyword name was altered;
  * an icon or color token ([ATK], [SAPPHIRE], [ARROWR]...) or a placeholder (<race>, #NAME#) that was translated;
  * invisible zero-width characters (U+FEFF, U+200B...) left inside words.

A text whose tags (<b>, <a ...>) still don't match the source after that is emptied: the game then shows that card's
English text rather than broken markup. Only those <target> texts change; the rest of the file is kept byte for byte.
It prints the units it could not repair, for a human (the translator) to look at.

Usage: tools/l10n_fix.py <in.xlf> <out.xlf>
"""
import html
import re
import sys

UNIT = re.compile(r'(<source[^>]*>)([^<]*)(</source>\s*<target[^>/]*>)([^<]*)(</target>)')
# Markup the game reads: tags, [..] tokens (icons, colors, [url=..], [-]), #PLACEHOLDERS#, {0}.
MARKUP = re.compile(r'<[^<>]*>|\[[^\[\]]*\]|#[A-Z_]+#|\{\d+\}')
CJK = re.compile(r'[　-〿一-鿿＀-￯]')
ZW = re.compile('[\ufeff\u200b-\u200d\u2060]')
URL = re.compile(r'\[url=[^\]]*\]')
TAG = re.compile(r'<[^<>]*>')


def esc(s):
    return s.replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;')


def tokens(s):
    return sorted(MARKUP.findall(s))


def repair(src, tgt):
    t = tgt
    # Card link closed with <a>: "<a data=...>Name<a>" -> "<a data=...>Name</a>".
    t = re.sub(r'(<a [^<>]*>[^<]*)<a>', r'\1</a>', t)
    # Keyword tooltips: same count as the source -> take the source's [url=...] in order.
    su, tu = URL.findall(src), URL.findall(t)
    if su and len(su) == len(tu) and su != tu:
        it = iter(su)
        t = URL.sub(lambda m: next(it), t)
    # Translated tokens: the source tokens missing from the target, in order, replace the target tokens that
    # contain CJK characters, in order, when there are as many of each.
    if tokens(src) != tokens(t):
        missing = list(MARKUP.findall(src))
        for tok in MARKUP.findall(t):
            if tok in missing:
                missing.remove(tok)
        translated = [m for m in MARKUP.finditer(t) if CJK.search(m.group(0))]
        if translated and len(translated) == len(missing):
            it = iter(missing)
            t = MARKUP.sub(lambda m: next(it) if CJK.search(m.group(0)) else m.group(0), t)
    return t


def main():
    data = open(sys.argv[1], encoding='utf-8', newline='').read()
    fixed, left, blanked = [0], [], [0]

    def sub(m):
        src, tgt = html.unescape(m.group(2)), html.unescape(m.group(4))
        clean = ZW.sub('', tgt)
        if not tgt or (clean == tgt and tokens(src) == tokens(tgt)):
            return m.group(0)
        new = repair(src, clean) if tokens(src) != tokens(clean) else clean
        if tokens(src) != tokens(new):
            left.append((src, new))
            if sorted(TAG.findall(src)) != sorted(TAG.findall(new)):
                new = ''   # broken tags: English text instead
                blanked[0] += 1
        if new == tgt:
            return m.group(0)
        fixed[0] += 1
        return m.group(1) + m.group(2) + m.group(3) + esc(new) + m.group(5)

    out = UNIT.sub(sub, data)
    open(sys.argv[2], 'w', encoding='utf-8', newline='').write(out)
    sys.stdout.reconfigure(encoding='utf-8')
    print('repaired: %d, still different from the source markup: %d (%d left in English)' % (fixed[0], len(left), blanked[0]))
    for src, tgt in left:
        print('  EN: ' + src[:200])
        print('  ->  ' + tgt[:200])


if __name__ == '__main__':
    main()
