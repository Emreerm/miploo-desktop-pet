<?php
declare(strict_types=1);
require __DIR__ . '/lib.php';

need_method('POST');
need_same_origin();
start_session();
$_SESSION = [];
session_destroy();
send(200, ['ok' => true]);
