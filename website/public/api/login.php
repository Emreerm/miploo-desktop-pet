<?php
/** Signs the owner in. The password is checked against a PBKDF2 hash from config.php; nothing secret lives in the repo. */
declare(strict_types=1);
require __DIR__ . '/lib.php';

need_method('POST');
need_same_origin();
if (!str_starts_with(strtolower((string) ($_SERVER['CONTENT_TYPE'] ?? '')), 'application/json')) fail(415, 'type');
$c = cfg();
if (!isset($c['password_hash'], $c['password_salt'], $c['password_iterations'])) fail(503, 'not-configured');

$password = body_json(1024)['password'] ?? '';
if (!is_string($password) || $password === '' || strlen($password) > 256) fail(400, 'password');

$db = db();
$now = time();
$who = visitor_hash(today($now));
$db->prepare('DELETE FROM logins WHERE ts < ?')->execute([$now - 86400]);
$mine = $db->prepare('SELECT COUNT(*) FROM logins WHERE who = ? AND ts > ?');
$mine->execute([$who, $now - 900]);
$all = $db->prepare('SELECT COUNT(*) FROM logins WHERE ts > ?');
$all->execute([$now - 900]);
// Five wrong tries per visitor, two hundred in all, per quarter hour.
if ((int) $mine->fetchColumn() >= 5 || (int) $all->fetchColumn() >= 200) fail(429, 'slow-down');

$hash = hash_pbkdf2('sha256', $password, (string) $c['password_salt'], (int) $c['password_iterations'], 64);
if (!hash_equals((string) $c['password_hash'], $hash)) {
    $db->prepare('INSERT INTO logins (ts, who) VALUES (?, ?)')->execute([$now, $who]);
    usleep(400000);
    fail(401, 'wrong');
}
start_session();
session_regenerate_id(true);
$_SESSION['admin_at'] = $now;
send(200, ['ok' => true]);
