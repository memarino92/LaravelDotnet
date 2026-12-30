<?php

namespace LaravelDotnetReference;

function encodingNames(): array
{
    $manifest = json_decode(file_get_contents(__DIR__.'/../upstream.json'), true, flags: JSON_THROW_ON_ERROR);
    $names = $manifest['dependencies']['mbstring']['canonicalNames'];
    $missing = array_diff($names, mb_list_encodings());
    if ($missing) throw new \RuntimeException('Reference runtime lacks pinned encodings: '.implode(', ', $missing));
    return $names;
}

function withEncodingDeprecations(callable $callback): mixed
{
    $seen = [];
    set_error_handler(static function ($severity, $message) use (&$seen) {
        if ($severity !== E_DEPRECATED || !preg_match('/^mb_(?:check_encoding|convert_encoding)\(\): Handling (Base64|Uuencode|HTML entities|QPrint) via mbstring is deprecated; /', $message, $match)) return false;
        $seen[$match[1]] = true;
        return true;
    });
    try { $result = $callback(); }
    finally { restore_error_handler(); }
    if (count($seen) !== 4) throw new \RuntimeException('Expected the four known transfer-encoding deprecations.');
    return $result;
}

function encodingBit(string $bitmap, int $index): bool
{
    return (ord($bitmap[$index >> 3]) & (1 << ($index & 7))) !== 0;
}

function setEncodingBit(string &$bitmap, int $index): void
{
    $offset = $index >> 3;
    $bitmap[$offset] = chr(ord($bitmap[$offset]) | (1 << ($index & 7)));
}
