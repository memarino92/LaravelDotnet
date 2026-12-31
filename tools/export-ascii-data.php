<?php
// Input files are hash-checked against the portable-ascii commit in upstream.json.
$languages = require $argv[1].'/ascii_by_languages.php';
$banks = [];
$files = glob($argv[1].'/x*.php');
sort($files, SORT_STRING);
foreach ($files as $file) $banks[substr(basename($file), 1, -4)] = require $file;
$merged = array_merge([], ...array_values($languages));
file_put_contents($argv[2], json_encode([
    'source' => 'voku/portable-ascii',
    'commit' => '50c513ec5ab7a47b81b6fce04a61eba791f37f55',
    'languages' => $languages,
    'merged' => $merged,
    'banks' => $banks,
], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
