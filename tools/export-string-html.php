<?php

namespace LaravelDotnetReference;

require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8) throw new \RuntimeException('HTML fixtures require pinned PHP 8.4.29.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\HtmlString::class))->getFileName()) !== hash_file('sha256', $argv[1].'/HtmlString.php')) throw new \RuntimeException('Installed HTML string differs from pin.');
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new \RuntimeException('Installed Stringable differs from pin.');
setlocale(LC_CTYPE, 'C');
$events = []; $depth = 0;
function htmlCall($value, $operation, $invoke) {
    $record = $GLOBALS['depth']++ === 0;
    try { $result = $invoke(); } finally { $GLOBALS['depth']--; }
    if ($record) $GLOBALS['events'][] = ['operation' => $operation, 'input' => $value === null ? null : base64_encode($value), 'result' => is_string($result) ? ['raw' => base64_encode($result)] : $result];
    return $result;
}
class ObservedHtmlString extends \Illuminate\Support\HtmlString
{
    public function toHtml() { return htmlCall($this->html, 'toHtml', fn()=>parent::toHtml()); }
    public function __toString() { return htmlCall($this->html, 'toString', fn()=>parent::__toString()); }
    public function isEmpty() { return htmlCall($this->html, 'isEmpty', fn()=>parent::isEmpty()); }
    public function isNotEmpty() { return htmlCall($this->html, 'isNotEmpty', fn()=>parent::isNotEmpty()); }
}
class HtmlCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned HTML equality failed.'); }
    public function assertEquals($expected, $actual) { if ($expected != $actual) throw new \RuntimeException('Pinned HTML equality failed.'); }
    public function assertTrue($value) { $this->assertSame(true, $value); }
    public function assertFalse($value) { $this->assertSame(false, $value); }
    public function assertIsString($value) { if (!is_string($value)) throw new \RuntimeException('Pinned HTML type failed.'); }
}
class_alias(HtmlCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayHtmlStringTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\HtmlString;', 'use LaravelDotnetReference\\ObservedHtmlString as HtmlString;', file_get_contents($argv[1].'/SupportHtmlStringTest.php')));
require $replay;
$originals = [];
foreach (['testToHtml', 'testToString', 'testIsEmpty', 'testIsNotEmpty'] as $method) {
    $events = [];
    (new \Illuminate\Tests\Support\SupportHtmlStringTest)->$method();
    $originals[] = ['method' => $method, 'events' => $events];
}
$events = [];
foreach ([null, '', '0', ' ', "\0", 'é😀', '<b>x&y</b>'] as $input) {
    $html = new ObservedHtmlString($input); $html->toHtml(); (string) $html; $html->isEmpty(); $html->isNotEmpty();
}
$values = $events;
$rows = [];
function stripped($value, $allowed) {
    $result = (new \Illuminate\Support\Stringable($value))->stripTags($allowed);
    $GLOBALS['rows'][] = ['raw' => base64_encode($value), 'allowed' => $allowed === null ? null : ['array' => is_array($allowed), 'values' => array_map(static fn($value) => base64_encode($value), is_array($allowed) ? array_values($allowed) : [$allowed])], 'result' => base64_encode((string) $result)];
}
$allowedValues = [null, '', '<b>', '<B><i><br>', '<a><p>', '<>', 'b', '<b attr>', '<b/>', "<b>\0<i>", [], ['b'], ['b', 'i', 'br'], ['<b>', '<i>'], ['key' => 'b', 'other' => 'a'], ["\xff"], "<\xff>"];
$subjects = ['', 'plain', 'before<br>after', '<b>x</b><i>y</i>', '<B a="1">é😀</B>', '<br/>tail', '<br />tail', '</ b>x', '<b/ >x', '<>', '<<b>>x', '< b>x', '<' . "\t" . 'b>x', '<b a="<x>">content</b>', '<b a="x>y">content</b>', '<a href="x" onclick="f()">x</a>', '<!-- <b>x</b> -->tail', '<!--x--!>tail', '<?php echo "x?>";?>tail', '<?php f( ?> ?> ) ?>tail', '<?xml version="1.0">tail', 'x<?xml version="1.0">tail', '<!DOCTYPE html><b>x</b>', '<!doctype b><b>x</b>', '<![CDATA[<b>x</b>]]>tail', '<b', '<b a="unterminated>', "x\0<b\0>x\0</b>\0", "\xff<b>\xfe</b>", '<b '.str_repeat('a', 2048).'>x</b>', '<b a=\'x\\\'>y\'>z</b>'];
foreach ($subjects as $subject) foreach ($allowedValues as $allowed) stripped($subject, $allowed);
foreach (['b', 'B', 'br', 'b/', '/b', 'b attr', "b\0", "\xff", 'é'] as $name)
    foreach (['', ' ', '\t', ' a="<x>"', ' a="x>y"', '/', '/ '] as $attribute)
        foreach (['<b><br>', ['b', 'br'], ['<b>'], null] as $allowed)
            stripped('pre<'.$name.$attribute.'>text</'.$name.'>post', $allowed);
for ($byte = 0; $byte < 256; $byte++) {
    foreach ([chr($byte).'<b>x</b>', '<b a="'.chr($byte).'">x</b>', '<'.chr($byte).'>x</'.chr($byte).'>', '<b>'.chr($byte).'</b>'] as $subject)
        foreach ([null, '<b>', ['b'], '<'.chr($byte).'>'] as $allowed) stripped($subject, $allowed);
}
$seed = 0x12345678;
function markupRandom() { return $GLOBALS['seed'] = (1664525 * $GLOBALS['seed'] + 1013904223) & 0xffffffff; }
$tokens = ['<', '>', '!', '?', '-', '(', ')', '"', "'", "\\", "\0", 'b', 'i', 'x', 'm', 'l', 'doctype', '/', ' ', "\t", "\xff"];
for ($case = 0; $case < 4096; $case++) {
    $subject = 'pre';
    $length = 8 + markupRandom() % 40;
    for ($index = 0; $index < $length; $index++) $subject .= $tokens[markupRandom() % count($tokens)];
    stripped($subject.'post', $allowedValues[markupRandom() % count($allowedValues)]);
}
file_put_contents($argv[2], '{"originals":'.json_encode($originals, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR).',"values":'.json_encode($values, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR).',"stripCases":['."\n".implode(",\n", array_map(static fn($row) => '  '.json_encode($row, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), $rows))."\n]}\n");
