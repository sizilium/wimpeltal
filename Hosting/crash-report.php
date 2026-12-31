<?php
// Optional PHP 8 endpoint. Deploy next to index.html only on a PHP host.
declare(strict_types=1);
ini_set('display_errors', '0');
header('Cache-Control: no-store');
header('Content-Type: text/plain');

function finishReport(int $status): void {
    http_response_code($status);
    exit;
}

if ($_SERVER['REQUEST_METHOD'] !== 'POST') finishReport(405);
if (($_SERVER['HTTP_SEC_FETCH_SITE'] ?? 'same-origin') !== 'same-origin') finishReport(403);
if (strtolower(trim(explode(';', $_SERVER['CONTENT_TYPE'] ?? '')[0])) !== 'application/json') finishReport(415);
if (intval($_SERVER['CONTENT_LENGTH'] ?? 0) > 512) finishReport(413);
$body = file_get_contents('php://input', false, null, 0, 513);
if ($body === false || strlen($body) > 512) finishReport(413);
$data = json_decode($body, true, 3);
if (!is_array($data) || count($data) !== 7 ||
    !is_string($data['version'] ?? null) || !preg_match('/\A[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,5}\z/', $data['version']) ||
    !in_array($data['phase'] ?? null, ['bootstrap','runtime','art','sprites','storage','textures','menu','game'], true) ||
    !in_array($data['code'] ?? null, ['interrupted','memory','graphics','network','wasm','syntax','script','promise',
        'startup','engine','contextlost','no-webgl2'], true) ||
    !in_array($data['platform'] ?? null, ['ios','android','windows','other'], true) ||
    !in_array($data['browser'] ?? null, ['safari','firefox','chrome','other'], true) ||
    !is_int($data['iosMajor'] ?? null) || $data['iosMajor'] < 0 || $data['iosMajor'] > 99 ||
    !is_int($data['line'] ?? null) || $data['line'] < 0 || $data['line'] > 1000000) finishReport(400);

// The administrator creates this private directory outside the document root.
// Fail closed rather than writing under a public URL on a restricted host.
$root = realpath($_SERVER['DOCUMENT_ROOT'] ?? '');
if (!$root || dirname($root) === $root) finishReport(503);
$dir = realpath(dirname($root) . '/wimpeltal-reports');
if (!$dir || !is_dir($dir) || dirname($dir) !== dirname($root) || $dir === $root) finishReport(503);
umask(0077);
$file = fopen($dir . '/reports.ndjson', 'a+b');
if (!$file || !flock($file, LOCK_EX)) finishReport(503);
$info = fstat($file);
if (!$info) finishReport(503);
// Bound storage even if this public endpoint is flooded. Keep one rotation.
if ($info['size'] >= 1048576) {
    rewind($file);
    $copy = file_put_contents($dir . '/previous.ndjson', $file, LOCK_EX);
    if ($copy !== $info['size'] || !ftruncate($file, 0)) finishReport(503);
}
$row = json_encode(['utc' => gmdate('c')] + $data) . "\n";
if (fwrite($file, $row) !== strlen($row) || !fflush($file)) finishReport(503);
fclose($file);
finishReport(204);
