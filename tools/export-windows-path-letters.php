<?php

if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8 || PHP_OS_FAMILY !== 'Windows' || sapi_windows_cp_get() !== 65001) throw new RuntimeException('Path metadata requires pinned Windows PHP 8.4.29 in UTF-8 mode.');
$ranges = []; $first = null; $last = null;
for ($point = 0; $point <= 0xffff; $point++) {
    $letter = false;
    if (($point < 0xd800 || $point > 0xdfff) && $point !== 47 && $point !== 92) {
        $text = mb_chr($point, 'UTF-8');
        $letter = dirname($text.':file') !== '.';
    }
    if ($letter) {
        if ($first === null) $first = $point;
        $last = $point;
    } elseif ($first !== null) { $ranges[] = [$first, $last]; $first = null; }
}
if ($first !== null) $ranges[] = [$first, $last];
$fallback = [];
for ($byte = 0; $byte < 256; $byte++) $fallback[] = base64_encode(dirname(chr($byte).'x/tail'));
file_put_contents($argv[2], json_encode(['php' => PHP_VERSION, 'codepage' => sapi_windows_cp_get(), 'letterRanges' => $ranges, 'fallbackParents' => $fallback], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
