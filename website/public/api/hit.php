<?php
/** Records one page view or one click on a store button. Answers 204 whatever happens: the page never waits on it. */
declare(strict_types=1);
require __DIR__ . '/lib.php';

need_method('POST');
need_same_origin();
$in = body_json(600);

$ua = (string) ($_SERVER['HTTP_USER_AGENT'] ?? '');
if ($ua === '' || preg_match('/bot|crawl|spider|slurp|preview|headless|lighthouse|monitor|curl|wget|python|scrapy|httpclient|facebookexternalhit/i', $ua)) send(204);

$type = $in['type'] ?? '';
if ($type !== 'view' && $type !== 'click') send(204);
$target = $type === 'click' ? ($in['target'] ?? '') : '';
if ($type === 'click' && $target !== 'mac' && $target !== 'windows') send(204);
$lang = ($in['lang'] ?? '') === 'tr' ? 'tr' : 'en';

// Only the referring site's host name is kept, never the full address.
$ref = '';
if (is_string($in['ref'] ?? null) && $in['ref'] !== '') {
    $host = strtolower((string) parse_url($in['ref'], PHP_URL_HOST));
    $mine = strtolower((string) preg_replace('/:\d+$/', '', (string) ($_SERVER['HTTP_HOST'] ?? '')));
    if ($host !== '' && $host !== $mine && preg_match('/^[a-z0-9.-]{1,80}$/', $host)) $ref = (string) preg_replace('/^www\./', '', $host);
}

$device = preg_match('/iPad|Tablet|(Android(?!.*Mobile))/i', $ua) ? 'tablet' : (preg_match('/Mobi|iPhone|Android/i', $ua) ? 'mobile' : 'desktop');
$os = match (true) {
    (bool) preg_match('/iPhone|iPad|iPod/i', $ua) => 'ios',
    (bool) preg_match('/Android/i', $ua) => 'android',
    (bool) preg_match('/Windows/i', $ua) => 'windows',
    (bool) preg_match('/Macintosh|Mac OS X/i', $ua) => 'mac',
    (bool) preg_match('/Linux|CrOS/i', $ua) => 'linux',
    default => 'other',
};

$now = time();
$day = today($now);
$visitor = visitor_hash($day);
try {
    $db = db();
    $q = $db->prepare('SELECT COUNT(*) FROM events WHERE visitor = ? AND ts > ?');
    $q->execute([$visitor, $now - 3600]);
    if ((int) $q->fetchColumn() >= 120) send(204);      // one visitor cannot flood the table
    $db->prepare('INSERT INTO events (ts, day, type, target, country, lang, device, os, ref, visitor) VALUES (?,?,?,?,?,?,?,?,?,?)')
        ->execute([$now, $day, $type, $target, country_of(client_ip()), $lang, $device, $os, $ref, $visitor]);
} catch (Throwable $e) {
    error_log('miploo stats: could not record an event');
}
send(204);
