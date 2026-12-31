<?php

require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8) throw new RuntimeException('Splitting fixtures require pinned 64-bit PHP 8.4.29.');
if (hash_file('sha256', (new ReflectionClass(Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new RuntimeException('Installed Stringable differs from pin.');
$rows = [];
function splitting($operation, $raw, $pattern, $limit = -1, $flags = 0) {
    $diagnostics = [];
    set_error_handler(static function ($severity, $message) use (&$diagnostics) { $diagnostics[] = $message; return true; });
    $numeric = $operation === 'chunk' || $operation === 'regex' && filter_var($pattern, FILTER_VALIDATE_INT) !== false;
    $result = []; $error = null;
    try {
        $text = new Illuminate\Support\Stringable($raw);
        $parts = match ($operation) {
            'explode' => $text->explode($pattern, $limit)->all(),
            'chunk' => $text->split($pattern)->all(),
            'regex' => $text->split($pattern, $limit, $flags | PREG_SPLIT_OFFSET_CAPTURE)->all(),
        };
        $offset = 0;
        foreach ($parts as $part) {
            if ($operation === 'regex' && !$numeric) [$bytes, $position] = $part;
            else { $bytes = $part; $position = $offset; $offset += strlen($part) + ($operation === 'explode' ? strlen($pattern) : 0); }
            $result[] = [base64_encode($bytes), $position];
        }
    } catch (ValueError $failure) { $error = get_class($failure); }
    finally { restore_error_handler(); }
    $GLOBALS['rows'][] = ['operation' => $operation, 'raw' => base64_encode($raw), 'pattern' => $operation === 'explode' ? base64_encode($pattern) : $pattern, 'limit' => $limit, 'flags' => $flags, 'numeric' => $numeric, 'result' => $result, 'error' => $error, 'diagnostics' => $diagnostics];
}
$inputs = ['', 'a', ',a,,b,', 'aaabaa', 'a,b;x', "é,😀,x", "a\r\nb\n", "a\0b", "\xff,a", "\xc3x", "\xe2\x82", "\xed\xa0\x80", "\xf0xxx"];
foreach ($inputs as $input) {
    foreach ([',', 'aa', 'é', "\0", "\xa9", ''] as $delimiter)
        foreach ([-2147483648, -3, -1, 0, 1, 2, 3, 2147483647] as $limit) splitting('explode', $input, $delimiter, $limit);
    foreach ([-1, 0, 1, 2, 3, PHP_INT_MAX] as $length) splitting('chunk', $input, $length);
    foreach (['/,/', '/(,)/', '/(x)|(,)/', '/(,)(x)?/', '/(?:)/', '/(?=a)/', '/a*/', '/a*|b/', '/\K/', '/\R/', '/./u', '/./', '//u', '/(é|😀)/u', '/\xA9/', '/(,)(?:(x)?)/', 'invalid', '/[/', '2', '+2', ' 2 ', '02', '0', '-1', '9223372036854775807', '9223372036854775808'] as $pattern)
        foreach ([-2, -1, 0, 1, 2, 3] as $limit)
            foreach ([0, 1, 2, 3, 4, 6, 7, 15] as $flags) splitting('regex', $input, $pattern, $limit, $flags);
}
for ($byte = 0; $byte < 256; $byte++) {
    $raw = chr($byte).'abc';
    splitting('chunk', $raw, 1);
    splitting('chunk', $raw, 2);
    splitting('explode', $raw, chr($byte), 2);
    splitting('regex', $raw, '//u', -1, 7);
    splitting('regex', $raw, '/(b)/', 2, 6);
}
foreach (["a\r\nb", "é😀", "\xff", ''] as $raw)
    foreach (['/(*CRLF)(?:)/', '/(*LF)(?:)/', '/(*UTF)(?:)/', '/(*BSR_ANYCRLF)\R/'] as $pattern)
        splitting('regex', $raw, $pattern, -1, 7);
splitting('regex', str_repeat('a', 100).'X', '/(*LIMIT_MATCH=10)(a+)+$/');
file_put_contents($argv[2], "[\n  ".implode(",\n  ", array_map(static fn($row) => json_encode($row, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), $rows))."\n]\n");
