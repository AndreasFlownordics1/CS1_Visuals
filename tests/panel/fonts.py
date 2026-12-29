"""Copies the game's two Open Sans fonts out of its files, for the panel test: python fonts.py <game folder> <target folder>"""
import mmap
import os
import re
import struct
import sys

game, target = sys.argv[1:]
wanted = {'Open Sans': 'OpenSans.ttf', 'Open Sans Semibold': 'OpenSansSemibold.ttf'}


def name_of(data, start):
    """The full name inside a font file, or None when this is not one."""
    tables = {bytes(data[i:i + 4]): struct.unpack_from('>I', data, i + 8)[0] for i in range(start + 12, start + 12 + 16 * data[start + 5], 16)}
    if b'name' not in tables:
        return None
    at = start + tables[b'name']
    count, texts = struct.unpack_from('>HH', data, at + 2)
    for i in range(count):
        platform, _, _, kind, length, offset = struct.unpack_from('>6H', data, at + 6 + 12 * i)
        if platform == 3 and kind == 4:
            return bytes(data[at + texts + offset:at + texts + offset + length]).decode('utf-16-be')


with open(os.path.join(game, 'Cities_Data', 'sharedassets6.assets'), 'rb') as file, mmap.mmap(file.fileno(), 0, access=mmap.ACCESS_READ) as data:
    for found in re.finditer(rb'\x00\x01\x00\x00\x00[\x0a-\x18]', data):
        start = found.start()
        # Unity writes the length of the file in front of it.
        size = struct.unpack_from('<I', data, start - 4)[0]
        if not 50000 < size < 2000000:
            continue
        try:
            name = name_of(data, start)
        except (struct.error, IndexError, UnicodeDecodeError):
            continue
        if name in wanted:
            with open(os.path.join(target, wanted.pop(name)), 'wb') as font:
                font.write(data[start:start + size])
        if not wanted:
            break
if wanted:
    sys.exit('Not found: ' + ', '.join(wanted))
