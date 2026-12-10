"""Create public/api/config.php with the admin password's hash. Run it yourself; the password is typed
at a hidden prompt, never passed on the command line, and the file it writes is git-ignored.

usage: python3 scripts/make_admin_config.py
"""
import getpass, hashlib, os, secrets, sys
from pathlib import Path

ITERATIONS = 310_000
dst = Path(os.environ.get('MIPLOO_CONFIG_OUT') or Path(__file__).resolve().parents[1] / 'public' / 'api' / 'config.php')
password = os.environ.get('MIPLOO_TEST_PASSWORD') or getpass.getpass('Admin password (at least 12 characters): ')
if len(password) < 12:
    sys.exit('Too short: use at least 12 characters.')
if not os.environ.get('MIPLOO_TEST_PASSWORD') and getpass.getpass('Again: ') != password:
    sys.exit('The two entries differ.')
salt = secrets.token_hex(16)
digest = hashlib.pbkdf2_hmac('sha256', password.encode(), salt.encode(), ITERATIONS).hex()
dst.write_text(f"""<?php
// Written by scripts/make_admin_config.py. Not in the repository. Upload it with the site.
return [
    'password_hash' => '{digest}',
    'password_salt' => '{salt}',
    'password_iterations' => {ITERATIONS},
    'salt' => '{secrets.token_hex(24)}',
    'timezone' => 'Europe/Istanbul',
];
""")
os.chmod(dst, 0o600)
print(f'Wrote {dst}')
