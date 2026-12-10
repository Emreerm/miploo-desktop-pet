<?php
/**
 * Shared code for the statistics endpoints. Nothing here prints anything when opened directly.
 * Visitors get no cookie and their IP address is never stored: it is only used, in memory,
 * to look up a country and to build a hash that changes every day.
 */
declare(strict_types=1);

function data_dir(): string
{
    static $dir = null;
    if ($dir !== null) return $dir;
    $env = getenv('MIPLOO_DATA_DIR');
    $root = rtrim((string) ($_SERVER['DOCUMENT_ROOT'] ?? ''), '/');
    // Preferred: beside the web root (on Hostinger, next to public_html), where no URL reaches it
    // and re-uploading the site cannot overwrite it. Fallback: api/data, closed by its .htaccess.
    $choices = array_filter([$env ?: null, $root !== '' ? dirname($root) . '/miploo-data' : null, __DIR__ . '/data']);
    foreach ($choices as $c) {
        if ((is_dir($c) || @mkdir($c, 0700, true)) && is_writable($c)) return $dir = $c;
    }
    fail(500, 'storage');
}

function cfg(): array
{
    static $c = null;
    if ($c !== null) return $c;
    foreach ([data_dir() . '/config.php', __DIR__ . '/config.php'] as $f) {
        if (is_file($f)) {
            $v = require $f;
            if (is_array($v)) return $c = $v;
        }
    }
    return $c = [];
}

function db(): PDO
{
    static $db = null;
    if ($db !== null) return $db;
    try {
        $db = new PDO('sqlite:' . data_dir() . '/miploo.sqlite', null, null, [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC,
        ]);
        $db->exec('PRAGMA busy_timeout = 3000');
        $db->exec('PRAGMA journal_mode = WAL');
        $db->exec('CREATE TABLE IF NOT EXISTS events (
            id INTEGER PRIMARY KEY, ts INTEGER NOT NULL, day TEXT NOT NULL, type TEXT NOT NULL, target TEXT NOT NULL DEFAULT "",
            country TEXT NOT NULL, lang TEXT NOT NULL, device TEXT NOT NULL, os TEXT NOT NULL, ref TEXT NOT NULL, visitor TEXT NOT NULL)');
        $db->exec('CREATE INDEX IF NOT EXISTS events_day ON events (day, type)');
        $db->exec('CREATE INDEX IF NOT EXISTS events_visitor ON events (visitor, ts)');
        $db->exec('CREATE TABLE IF NOT EXISTS logins (ts INTEGER NOT NULL, who TEXT NOT NULL)');
    } catch (Throwable $e) {
        error_log('miploo stats: database unavailable');
        fail(500, 'storage');
    }
    return $db;
}

function send(int $code, ?array $body = null): never
{
    http_response_code($code);
    header('Cache-Control: no-store');
    header('X-Content-Type-Options: nosniff');
    if ($body !== null) {
        header('Content-Type: application/json; charset=utf-8');
        echo json_encode($body, JSON_UNESCAPED_UNICODE);
    }
    exit;
}

function fail(int $code, string $error): never
{
    send($code, ['ok' => false, 'error' => $error]);
}

function need_method(string $method): void
{
    if (($_SERVER['REQUEST_METHOD'] ?? '') !== $method) fail(405, 'method');
}

/** A browser sends Origin on every cross-site POST: refuse any that is not this site. */
function need_same_origin(): void
{
    $origin = (string) ($_SERVER['HTTP_ORIGIN'] ?? '');
    if ($origin === '') return;
    $host = strtolower((string) parse_url($origin, PHP_URL_HOST));
    $port = parse_url($origin, PHP_URL_PORT);
    $mine = strtolower((string) ($_SERVER['HTTP_HOST'] ?? ''));
    if ($host === '' || ($host !== $mine && $host . ':' . $port !== $mine)) fail(403, 'origin');
}

function body_json(int $max = 2048): array
{
    $raw = (string) file_get_contents('php://input', false, null, 0, $max + 1);
    if (strlen($raw) > $max) fail(413, 'too-large');
    $v = json_decode($raw, true);
    return is_array($v) ? $v : [];
}

function client_ip(): string
{
    return (string) ($_SERVER['REMOTE_ADDR'] ?? '');
}

function today(?int $ts = null): string
{
    $tz = new DateTimeZone((string) (cfg()['timezone'] ?? 'Europe/Istanbul'));
    return (new DateTimeImmutable('@' . ($ts ?? time())))->setTimezone($tz)->format('Y-m-d');
}

/** One visitor on one day. The salt and the date make it useless for following anyone across days. */
function visitor_hash(string $day): string
{
    $salt = (string) (cfg()['salt'] ?? 'unconfigured');
    return substr(hash('sha256', $salt . '|' . $day . '|' . client_ip() . '|' . ($_SERVER['HTTP_USER_AGENT'] ?? '')), 0, 16);
}

/** Two-letter country of an address from geo.bin (see scripts/build_geo.py); "ZZ" when unknown. */
function country_of(string $ip): string
{
    $packed = @inet_pton($ip);
    if ($packed === false) return 'ZZ';
    if (strlen($packed) === 16 && str_starts_with($packed, str_repeat("\0", 10) . "\xff\xff")) $packed = substr($packed, 12);
    $f = @fopen(__DIR__ . '/geo.bin', 'rb');
    if ($f === false) return 'ZZ';
    try {
        $head = (string) fread($f, 14);
        if (strlen($head) !== 14 || !str_starts_with($head, 'MPGEO1')) return 'ZZ';
        ['a' => $n4, 'b' => $n6] = unpack('Na/Nb', substr($head, 6));
        [$key, $size, $base, $n] = strlen($packed) === 4
            ? [$packed, 6, 14, $n4]
            : [substr($packed, 0, 8), 10, 14 + $n4 * 6, $n6];
        $klen = $size - 2;
        $lo = 0; $hi = $n - 1; $cc = 'ZZ';
        while ($lo <= $hi) {                       // the last record whose start is not after the address
            $mid = intdiv($lo + $hi, 2);
            fseek($f, $base + $mid * $size);
            $rec = (string) fread($f, $size);
            if (strlen($rec) !== $size) return 'ZZ';
            if (strcmp(substr($rec, 0, $klen), $key) <= 0) { $cc = substr($rec, $klen, 2); $lo = $mid + 1; }
            else $hi = $mid - 1;
        }
        return preg_match('/^[A-Z]{2}$/', $cc) ? $cc : 'ZZ';
    } finally {
        fclose($f);
    }
}

function start_session(): void
{
    $https = (($_SERVER['HTTPS'] ?? '') !== '' && $_SERVER['HTTPS'] !== 'off') || ($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https';
    session_name('miploo_admin');
    session_set_cookie_params(['lifetime' => 0, 'path' => '/', 'secure' => $https, 'httponly' => true, 'samesite' => 'Strict']);
    ini_set('session.use_strict_mode', '1');
    session_start();
}

const SESSION_SECONDS = 8 * 3600;

function is_admin(): bool
{
    start_session();
    $at = (int) ($_SESSION['admin_at'] ?? 0);
    return $at > 0 && time() - $at < SESSION_SECONDS;
}
