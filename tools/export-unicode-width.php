<?php

if (PHP_VERSION !== '8.4.29') throw new RuntimeException('Use the pinned PHP 8.4.29 runtime.');
$ranges = [];
$previous = 1;
$start = 0;
$last = -1;
$digest = hash_init('sha256');
$count = 0;
for ($code = 0; $code <= 0x10ffff; $code++) {
    if ($code >= 0xd800 && $code <= 0xdfff) continue;
    $width = mb_strwidth(mb_chr($code, 'UTF-8'), 'UTF-8');
    hash_update($digest, chr($width));
    if ($width !== $previous || $code !== $last + 1) {
        if ($previous !== 1) $ranges[] = [$start, $last, $previous];
        $start = $code;
        $previous = $width;
    }
    $last = $code;
    $count++;
}
if ($previous !== 1) $ranges[] = [$start, $last, $previous];
file_put_contents($argv[2], json_encode(['php' => PHP_VERSION, 'scalarCount' => $count, 'sha256' => hash_final($digest), 'sourceHash' => hash_file('sha256', $argv[1].'/unicode_data.h'), 'ranges' => $ranges], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
