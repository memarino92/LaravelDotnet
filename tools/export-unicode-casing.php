<?php

if (PHP_VERSION !== '8.4.29' || PCRE_VERSION !== '10.44 2024-06-07') throw new RuntimeException('Use pinned PHP 8.4.29 / PCRE 10.44.');
$lower = [];
$upper = [];
$title = [];
$ranges = [];
$start = 0;
$last = -1;
$previous = 0;
$digest = hash_init('sha256');
$wordDigest = hash_init('sha256');
$titleDigest = hash_init('sha256');
$splitDigest = hash_init('sha256');
$modeDigest = hash_init('sha256');
$modes = [MB_CASE_UPPER => 'upper', MB_CASE_LOWER => 'lower', MB_CASE_TITLE => 'title', MB_CASE_FOLD => 'fold', MB_CASE_UPPER_SIMPLE => 'upperSimple', MB_CASE_LOWER_SIMPLE => 'lowerSimple', MB_CASE_TITLE_SIMPLE => 'titleSimple', MB_CASE_FOLD_SIMPLE => 'foldSimple'];
$extraMappings = ['fold' => [], 'upperSimple' => [], 'lowerSimple' => [], 'titleSimple' => [], 'foldSimple' => []];
$count = 0;
for ($code = 0; $code <= 0x10ffff; $code++) {
    if ($code >= 0xd800 && $code <= 0xdfff) continue;
    $text = mb_chr($code, 'UTF-8');
    $down = mb_strtolower($text, 'UTF-8');
    $up = mb_strtoupper($text, 'UTF-8');
    $firstUp = mb_ucfirst($text, 'UTF-8');
    if ($down !== $text) $lower[$code] = $down;
    if ($up !== $text) $upper[$code] = $up;
    if ($firstUp !== $text) $title[$code] = $firstUp;
    foreach ($modes as $mode => $name) {
        $converted = mb_convert_case($text, $mode, 'UTF-8');
        if (isset($extraMappings[$name]) && $converted !== $text) $extraMappings[$name][$code] = $converted;
        hash_update($modeDigest, $converted."\0".mb_convert_case('a'.$text.'Σ', $mode, 'UTF-8')."\0");
    }
    hash_update($digest, $down."\0".$up."\0".mb_lcfirst($text, 'UTF-8')."\0".$firstUp."\0".mb_strtolower('A'.$text.'Σ', 'UTF-8')."\0".mb_strtolower('AΣ'.$text.'A', 'UTF-8')."\0");
    $word = preg_replace_callback('/(^|[ \t\r\n\f\v])(\p{Ll})/u', static fn ($match) => $match[1].mb_strtoupper($match[2], 'UTF-8'), $text);
    $overlap = preg_replace_callback('/(^|[a])(\p{Ll})/u', static fn ($match) => $match[1].mb_strtoupper($match[2], 'UTF-8'), 'a'.$text.'a');
    hash_update($wordDigest, $word."\0".$overlap."\0");
    hash_update($titleDigest, mb_convert_case($text, MB_CASE_TITLE, 'UTF-8')."\0".mb_convert_case('a'.$text.'A', MB_CASE_TITLE, 'UTF-8')."\0".mb_convert_case('Σ'.$text.'Σ', MB_CASE_TITLE, 'UTF-8')."\0");
    hash_update($splitDigest, implode("\0", preg_split('/(?=\p{Lu})/u', 'a'.$text, -1, PREG_SPLIT_NO_EMPTY))."\0");
    // Observe mbstring's contextual properties directly; PCRE can use a different Unicode version.
    $cased = str_ends_with(mb_strtolower($text.'Σ', 'UTF-8'), 'ς');
    $ignorable = !$cased && mb_substr(mb_strtolower('AΣ'.$text.'A', 'UTF-8'), 1, 1, 'UTF-8') === 'σ';
    $flags = ($cased ? 1 : 0) | ($ignorable ? 2 : 0) | (preg_match('/\p{Ll}/u', $text) ? 4 : 0) | (preg_match('/\p{Lu}/u', $text) ? 8 : 0);
    if ($flags !== $previous || $code !== $last + 1) {
        if ($previous) $ranges[] = [$start, $last, $previous];
        $start = $code;
        $previous = $flags;
    }
    $last = $code;
    $count++;
}
if ($previous) $ranges[] = [$start, $last, $previous];
file_put_contents($argv[2], json_encode(['php' => PHP_VERSION, 'pcre' => PCRE_VERSION, 'scalarCount' => $count, 'sha256' => hash_final($digest), 'wordSha256' => hash_final($wordDigest), 'titleSha256' => hash_final($titleDigest), 'splitSha256' => hash_final($splitDigest), 'modeSha256' => hash_final($modeDigest), 'sourceHash' => hash_file('sha256', $argv[1].'/unicode_data.h'), 'pcreSourceHash' => hash_file('sha256', $argv[1].'/pcre2_ucd.c'), 'lower' => $lower, 'upper' => $upper, 'title' => $title, 'ranges' => $ranges] + $extraMappings, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
