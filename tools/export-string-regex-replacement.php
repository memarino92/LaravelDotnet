<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8) throw new \RuntimeException('Replacement fixtures require pinned 64-bit PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
function nativeReplacement($value) {
    if (is_string($value)) return ['kind' => 'bytes', 'raw' => base64_encode($value)];
    if (is_float($value)) return ['kind' => 'float', 'bits' => base64_encode(pack('e', $value))];
    if (is_array($value)) {
        $entries = [];
        foreach ($value as $key => $item) $entries[] = ['key' => (string) $key, 'value' => nativeReplacement($item)];
        return ['kind' => 'array', 'entries' => $entries];
    }
    if (is_object($value)) return nativeReplacement((string) $value);
    return $value;
}
$rows = [];
function observeReplacement($pattern, $replacement, $subject, $limit = -1) {
    $isCallback = $replacement instanceof \Closure;
    $calls = [];
    $invoke = $isCallback ? function ($captures) use ($replacement, &$calls) {
        $arguments = nativeReplacement($captures);
        $result = $replacement($captures);
        $calls[] = ['captures' => $arguments, 'result' => nativeReplacement($result)];
        return $result;
    } : $replacement;
    $diagnostics = []; $exception = null; $result = null;
    set_error_handler(static function ($severity, $message) use (&$diagnostics) { $diagnostics[] = $message; return true; });
    try { $result = \Illuminate\Support\Str::replaceMatches($pattern, $invoke, $subject, $limit); }
    catch (\TypeError|\ValueError $error) { $exception = get_class($error); }
    finally { $errorCode = preg_last_error(); restore_error_handler(); }
    $GLOBALS['rows'][] = ['pattern' => nativeReplacement($pattern), 'replacement' => $isCallback ? null : nativeReplacement($replacement), 'subject' => nativeReplacement($subject), 'limit' => $limit, 'callback' => $isCallback, 'calls' => $calls, 'result' => nativeReplacement($result), 'exception' => $exception, 'errorCode' => $errorCode, 'diagnostics' => $diagnostics];
    return $result;
}
class ObservedReplacement
{
    public static function replaceMatches($pattern, $replacement, $subject, $limit = -1) { return observeReplacement($pattern, $replacement, $subject, $limit); }
}
class ReplacementCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned replacement equality failed.'); }
}
class_alias(ReplacementCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedReplacement as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
(new \Illuminate\Tests\Support\SupportStrTest)->testReplaceMatches();
$originalCalls = count($rows);
$patterns = ['/a/', '/(a)(b)?/', '/(?<n>a)|(?<n>b)(c)?/J', '/(x)|(a)/', '//', '/a*|b/', '/./u', '/./', '/a\Kb/', '/(*CRLF)(?:)/', '/(*UTF)(?:)/', '/[/'];
$subjects = ['', 'a', 'aba', 'ab ab', 'é😀a', "a\r\nb", "a\0b", "a\xffb"];
$replacements = ['', '$0', '$1$2', '${1}0', '\1\0', '$99|$100', '\$1|\\1', '${x}|$x|$01', "\xff$1", null, 1.25];
foreach ($subjects as $subject) foreach ($patterns as $pattern) foreach ($replacements as $replacement)
    foreach ([-2, -1, 0, 1, 2] as $limit) observeReplacement($pattern, $replacement, $subject, $limit);
$callbacks = [
    'join' => static fn($captures) => implode('|', $captures),
    'count' => static fn($captures) => -count($captures) / 2,
    'literal' => static fn($captures) => '$1\\0',
    'null' => static fn($captures) => null,
    'false' => static fn($captures) => false,
    'array' => static fn($captures) => ['array'],
];
foreach ($subjects as $subject) foreach ($patterns as $pattern) foreach ($callbacks as $callback)
    foreach ([-1, 0, 1, 2] as $limit) observeReplacement($pattern, $callback, $subject, $limit);
foreach ([['/a/', '/b/'], ['first' => '/a/', 'last' => '/b/'], [], ['/a/', '/[/'], '/a/'] as $pattern)
    foreach (['x', ['x'], ['x', 'y', 'z']] as $replacement)
        foreach ([['a', 'b', 'ab'], ['first' => 'a', 'bad' => "\xff", 'last' => 'b'], [], ['nested' => ['a']]] as $subject)
            foreach ([-1, 0, 1] as $limit) observeReplacement($pattern, $replacement, $subject, $limit);
foreach ([['/a/', '/b/'], '/./u', '/(?<n>a)|(?<n>b)(c)?/J'] as $pattern)
    foreach ([['a', 'b', 'ab'], ['first' => 'ab', 'bad' => "\xff", 'last' => 'b']] as $subject)
        observeReplacement($pattern, $callbacks['join'], $subject, 1);
foreach (['/(*LIMIT_MATCH=10)a|((b+)+c)/', '/(*LIMIT_MATCH=10)a|(b+)+c/'] as $pattern) {
    observeReplacement($pattern, 'x', 'a'.str_repeat('b', 100).'X');
    observeReplacement($pattern, $callbacks['join'], 'a'.str_repeat('b', 100).'X');
}
for ($byte = 0; $byte < 256; $byte++) {
    observeReplacement('/(.)/', '$1$0', chr($byte).'ab', 2);
    observeReplacement('/(.)/u', $callbacks['join'], chr($byte).'ab', 2);
    observeReplacement('/a/', chr($byte).'$0', 'aba');
}
observeReplacement('/(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)/', '$10|${11}|\\11|$01|$100|$99', 'abcdefghijk');
observeReplacement('/(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)/', $callbacks['join'], 'abcdefghijk');
observeReplacement('/(?<same>a)(?<same>b)/J', $callbacks['join'], 'ab');
file_put_contents($argv[2], '{"originalMethods":["testReplaceMatches"],"originalCalls":'.$originalCalls.',"cases":['."\n".implode(",\n", array_map(static fn($row) => '  '.json_encode($row, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), $rows))."\n]}\n");
