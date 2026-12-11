#!/usr/bin/env python3
"""Makes help/Help.html from README.md (each "## Heading" is a section; the build instructions are left out).
Run it after changing README.md, then commit the result."""
import os, re, sys, html
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from helpcore import *

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
text = open(os.path.join(root, 'README.md'), encoding='utf-8').read().replace('\r', '')
head, *rest = re.split(r'^## (.+?)\s*$', text, flags=re.M)
intro = [l for l in head.split('\n') if l.strip() and not l.startswith('# ')]
sections = []
for i in range(0, len(rest), 2):
    title, body = rest[i], rest[i + 1]
    if title == 'Building': continue
    sections.append((slug(title), title, blocks_to_html(body, keys=(title == 'Keys')), []))
out = page("Dasher's Detour help", '\n'.join('<p>%s</p>' % inline(l) for l in intro) +
           '\n<p>In a screen reader, press H to move from heading to heading. In the game, F1 reads the keys aloud and F10 opens this page.</p>', sections)
os.makedirs(os.path.join(root, 'help'), exist_ok=True)
open(os.path.join(root, 'help', 'Help.html'), 'w', encoding='utf-8').write(out)
print('wrote help/Help.html', len(out), 'bytes')
