# Shared by the help makers: turns plain text into HTML with headings, lists and a contents list.
import html, re

CSS = '''body { font-family: Segoe UI, Arial, sans-serif; line-height: 1.5; max-width: 52em; margin: 1em auto; padding: 0 1em; color: #1b1b1b; background: #fff; }
h1, h2, h3 { line-height: 1.25; }
h2 { border-bottom: 2px solid #4d7a2a; padding-bottom: .2em; margin-top: 2em; }
kbd { font-family: Consolas, monospace; background: #eef3e6; border: 1px solid #a5bb86; border-radius: 3px; padding: 0 .3em; }
a { color: #0b4fa8; }
nav ul { columns: 2; }
@media (prefers-color-scheme: dark) { body { background: #111; color: #eee; } a { color: #8ab4ff; } kbd { background: #1f2a14; border-color: #5b7440; } }
@media (forced-colors: active) { h2 { border-bottom-color: CanvasText; } }'''

def slug(s):
    return re.sub(r'[^a-z0-9]+', '-', s.lower()).strip('-') or 'section'

def inline(text):
    t = html.escape(text, quote=False)
    t = re.sub(r'`([^`]+)`', r'<code>\1</code>', t)
    t = re.sub(r'\[([^\]]+)\]\((https?://[^)]+)\)', r'<a href="\2">\1</a>', t)
    return t

KEYLINE = re.compile(r'^((?:[A-Z][A-Za-z0-9]*|\d|Page Up|Page Down)(?:[+ ,/&-]+(?:and |or )?[A-Za-z0-9]+){0,5}): (.+)$')

def keyline(line):
    m = KEYLINE.match(line)
    if m and len(m.group(1)) <= 34:
        return '<kbd>%s</kbd>: %s' % (html.escape(m.group(1), quote=False), inline(m.group(2)))
    return inline(line)

def blocks_to_html(text, keys=False):
    """Blank-line separated blocks. A block of several lines, or lines starting with "- ", becomes a list."""
    out = []
    for block in re.split(r'\n\s*\n', text.strip('\n')):
        lines = [l.rstrip() for l in block.split('\n') if l.strip()]
        if not lines: continue
        # a lead-in line followed by "- " items
        lead = []
        while lines and not lines[0].lstrip().startswith(('- ', '* ')) and len(lines) > 1 and any(l.lstrip().startswith(('- ', '* ')) for l in lines):
            lead.append(lines.pop(0))
        for l in lead: out.append('<p>%s</p>' % inline(l))
        if all(l.lstrip().startswith(('- ', '* ')) for l in lines):
            out.append('<ul>\n%s\n</ul>' % '\n'.join('<li>%s</li>' % (keyline(l.lstrip()[2:]) if keys else inline(l.lstrip()[2:])) for l in lines))
        elif len(lines) == 1:
            out.append('<p>%s</p>' % (keyline(lines[0]) if keys and KEYLINE.match(lines[0]) else inline(lines[0])))
        else:
            out.append('<ul>\n%s\n</ul>' % '\n'.join('<li>%s</li>' % (keyline(l) if keys else inline(l)) for l in lines))
    return '\n'.join(out)

def page(title, intro, sections):
    """sections: list of (id, title, html, [(subid, subtitle)])"""
    toc = []
    for sid, st, _, subs in sections:
        li = '<li><a href="#%s">%s</a>' % (sid, html.escape(st))
        if subs:
            li += '\n<ul>\n' + '\n'.join('<li><a href="#%s">%s</a></li>' % (a, html.escape(b)) for a, b in subs) + '\n</ul>'
        toc.append(li + '</li>')
    body = '\n'.join('<h2 id="%s">%s</h2>\n%s' % (sid, html.escape(st), h) for sid, st, h, _ in sections)
    return '''<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>%s</title>
<style>
%s
</style>
</head>
<body>
<header>
<h1>%s</h1>
%s
</header>
<nav aria-label="Contents">
<h2 id="contents">Contents</h2>
<ul>
%s
</ul>
</nav>
<main>
%s
</main>
</body>
</html>
''' % (html.escape(title), CSS, html.escape(title), intro, '\n'.join(toc), body)
