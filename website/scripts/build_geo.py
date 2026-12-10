"""Build public/api/geo.bin, the IP-to-country file the statistics endpoint reads.

usage: build_geo.py <dbip-country-lite-YYYY-MM.csv.gz>
Source: DB-IP "IP to Country Lite" (https://db-ip.com/db/download/ip-to-country-lite), CC BY 4.0.

Format: "MPGEO1", uint32 n4, uint32 n6 (big endian); n4 records of [uint32 start, 2-letter country];
n6 records of [first 8 bytes of the start address, 2-letter country]. Records are sorted by start;
a record covers every address up to the next record's start. "ZZ" means unknown.
"""
import csv, gzip, ipaddress, struct, sys
from pathlib import Path

v4, v6 = [], []
with gzip.open(sys.argv[1], 'rt', encoding='utf-8') as f:
    for start, _end, cc in csv.reader(f):
        cc = cc if len(cc) == 2 and cc.isalpha() else 'ZZ'
        ip = ipaddress.ip_address(start)
        if ip.version == 4:
            v4.append((int(ip), cc))
        else:
            v6.append((int(ip) >> 64, cc))


def squash(rows):
    rows.sort()
    out = []
    for start, cc in rows:
        if out and out[-1][0] == start:
            continue                      # two ranges inside one /64: keep the first
        if out and out[-1][1] == cc:
            continue
        out.append((start, cc))
    return out


v4, v6 = squash(v4), squash(v6)
dst = Path(__file__).resolve().parents[1] / 'public' / 'api' / 'geo.bin'
with open(dst, 'wb') as o:
    o.write(b'MPGEO1' + struct.pack('>II', len(v4), len(v6)))
    for start, cc in v4:
        o.write(struct.pack('>I', start) + cc.encode())
    for start, cc in v6:
        o.write(struct.pack('>Q', start) + cc.encode())
print(f'{dst}: {len(v4)} IPv4 and {len(v6)} IPv6 ranges, {dst.stat().st_size} bytes')
