<?php
/** The numbers behind the admin page, for the last N days. Signed-in owner only. */
declare(strict_types=1);
require __DIR__ . '/lib.php';

need_method('GET');
if (!is_admin()) fail(401, 'sign-in');

$days = (int) ($_GET['days'] ?? 30);
if (!in_array($days, [7, 30, 90, 365], true)) $days = 30;
$tz = new DateTimeZone((string) (cfg()['timezone'] ?? 'Europe/Istanbul'));
$end = new DateTimeImmutable('today', $tz);
$from = $end->modify('-' . ($days - 1) . ' days')->format('Y-m-d');
$prevFrom = $end->modify('-' . (2 * $days - 1) . ' days')->format('Y-m-d');
$prevTo = $end->modify('-' . $days . ' days')->format('Y-m-d');
$to = $end->format('Y-m-d');
$db = db();

$totals = function (string $a, string $b) use ($db): array {
    $q = $db->prepare('SELECT
        SUM(type = "view") AS views,
        COUNT(DISTINCT CASE WHEN type = "view" THEN day || visitor END) AS visitors,
        SUM(type = "click") AS clicks,
        SUM(type = "click" AND target = "mac") AS mac,
        SUM(type = "click" AND target = "windows") AS windows,
        COUNT(DISTINCT CASE WHEN type = "click" THEN day || visitor END) AS clickers
        FROM events WHERE day BETWEEN ? AND ?');
    $q->execute([$a, $b]);
    return array_map('intval', $q->fetch() ?: []);
};

$byDay = [];
$q = $db->prepare('SELECT day, SUM(type = "view") AS views, COUNT(DISTINCT CASE WHEN type = "view" THEN visitor END) AS visitors,
    SUM(type = "click") AS clicks FROM events WHERE day BETWEEN ? AND ? GROUP BY day');
$q->execute([$from, $to]);
foreach ($q as $r) $byDay[$r['day']] = $r;
$series = [];
for ($d = $end->modify('-' . ($days - 1) . ' days'); $d <= $end; $d = $d->modify('+1 day')) {
    $k = $d->format('Y-m-d');
    $series[] = ['day' => $k, 'views' => (int) ($byDay[$k]['views'] ?? 0), 'visitors' => (int) ($byDay[$k]['visitors'] ?? 0), 'clicks' => (int) ($byDay[$k]['clicks'] ?? 0)];
}

$group = function (string $column, string $where = 'type = "view"', int $limit = 12) use ($db, $from, $to): array {
    $q = $db->prepare("SELECT $column AS name, COUNT(DISTINCT day || visitor) AS visitors, COUNT(*) AS events
        FROM events WHERE day BETWEEN ? AND ? AND $where GROUP BY $column ORDER BY visitors DESC, events DESC LIMIT $limit");
    $q->execute([$from, $to]);
    return array_map(fn ($r) => ['name' => (string) $r['name'], 'visitors' => (int) $r['visitors'], 'events' => (int) $r['events']], $q->fetchAll());
};

$countries = $group('country', 'type = "view"', 60);
$clicksByCountry = [];
foreach ($group('country', 'type = "click"', 60) as $r) $clicksByCountry[$r['name']] = $r['events'];
foreach ($countries as &$c) $c['clicks'] = $clicksByCountry[$c['name']] ?? 0;
unset($c);

send(200, [
    'ok' => true,
    'days' => $days, 'from' => $from, 'to' => $to,
    'totals' => $totals($from, $to),
    'previous' => $totals($prevFrom, $prevTo),
    'series' => $series,
    'countries' => $countries,
    'referrers' => $group('ref', 'type = "view" AND ref <> ""', 10),
    'devices' => $group('device'),
    'systems' => $group('os'),
    'languages' => $group('lang'),
]);
