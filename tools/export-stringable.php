<?php

namespace LaravelDotnetReference;

require $argv[3];
require $argv[1].'/FoundationHelpers.php';
$encryptionEntropy = 0;
function encryptionReferenceBytes($length) {
    $bytes = '';
    while (strlen($bytes) < $length) $bytes .= hash('sha256', 'LaravelDotnet fluent encryption '.($GLOBALS['encryptionEntropy']++), true);
    return substr($bytes,0,$length);
}
eval('namespace Illuminate\\Encryption; function random_bytes($length) { return \\LaravelDotnetReference\\encryptionReferenceBytes($length); }');
require $argv[1].'/StringableObjectStub.php';
set_error_handler(static function ($severity, $message) { throw new \RuntimeException($message); });
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Stringable::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Stringable.php')) throw new \RuntimeException('Installed Stringable differs from pin.');
$trace = [];
$depth = 0;
function native($value) {
    if ($value instanceof \Illuminate\Support\Stringable) return ['type' => 'stringable', 'id' => spl_object_id($value), 'raw' => base64_encode($value instanceof ObservedStringable ? $value->referenceBytes() : (string) $value)];
    if (is_string($value)) return ['type' => 'bytes', 'raw' => base64_encode($value)];
    if (is_float($value)) return ['type' => 'float', 'value' => is_finite($value) ? $value : (string) $value, 'bits' => base64_encode(pack('e', $value))];
    if ($value instanceof \Illuminate\Support\Collection || is_array($value)) {
        $entries = [];
        foreach ($value as $key => $item) $entries[] = ['key' => (string) $key, 'value' => native($item)];
        return ['type' => $value instanceof \Illuminate\Support\Collection ? 'collection' : 'array', 'entries' => $entries];
    }
    if ($value instanceof \League\CommonMark\Extension\ExtensionInterface) return ['type' => 'markdown-extension', 'configured' => $value->configured ?? null];
    if (is_object($value) && method_exists($value, '__toString')) return native((string) $value);
    if (is_object($value)) throw new \RuntimeException('Unsupported reference object '.get_class($value));
    return $value;
}
function observe($receiver, $name, $arguments, $invoke) {
    $record = $GLOBALS['depth'] === 0;
    $GLOBALS['depth']++;
    try { $result = $invoke(); } finally { $GLOBALS['depth']--; }
    if ($record) {
        $args = [];
        foreach ($arguments as $key => $value) $args[] = ['key' => (string) $key, 'value' => native($value)];
        $normalized = in_array(strtolower($name), ['charat', 'position'], true) && $result === false ? null : $result;
        $GLOBALS['trace'][] = ['op' => 'call', 'id' => spl_object_id($receiver), 'method' => $name, 'arguments' => $args, 'result' => native($normalized)];
    }
    return $result;
}
function observeCallbacks($receiver, $name, $arguments, $invoke) {
    if ($GLOBALS['depth'] !== 0) return $invoke($arguments);
    $encoded = [];
    $wrapped = $arguments;
    foreach ($arguments as $key => $argument) {
        if (!$argument instanceof \Closure) { $encoded[$key] = native($argument); continue; }
        $encoded[$key] = ['type' => 'callback', 'invocations' => []];
        $wrapped[$key] = function (...$values) use ($argument, &$encoded, $key) {
            $parentTrace = $GLOBALS['trace']; $parentDepth = $GLOBALS['depth'];
            $GLOBALS['trace'] = []; $GLOBALS['depth'] = 0;
            $inputs = array_map(__NAMESPACE__.'\\native', $values);
            try {
                $result = $argument(...$values);
                $encoded[$key]['invocations'][] = ['arguments' => $inputs, 'events' => $GLOBALS['trace'], 'result' => native($result)];
                return $result;
            } finally { $GLOBALS['trace'] = $parentTrace; $GLOBALS['depth'] = $parentDepth; }
        };
    }
    $GLOBALS['depth']++;
    try { $result = $invoke($wrapped); } finally { $GLOBALS['depth']--; }
    $args = [];
    foreach ($encoded as $key => $value) $args[] = ['key' => (string) $key, 'value' => $value];
    $GLOBALS['trace'][] = ['op' => 'call', 'id' => spl_object_id($receiver), 'method' => $name, 'arguments' => $args, 'result' => native($result)];
    return $result;
}
$inventory = json_decode(file_get_contents(__DIR__.'/stringable-methods.json'), true, flags: JSON_THROW_ON_ERROR);
$names = array_unique([...array_column($inventory, 'php'), '__toString', 'jsonSerialize', 'value', 'toString', 'exactly', 'isEmpty', 'isNotEmpty', 'isBlank', 'isNotBlank', 'append', 'prepend', 'newLine', 'offsetGet', 'offsetExists', 'offsetSet', 'offsetUnset']);
$declaration = 'namespace LaravelDotnetReference; class ObservedStringable extends \\Illuminate\\Support\\Stringable { public function referenceBytes(){return $this->value;} public function __construct($value=""){parent::__construct($value);if($GLOBALS["depth"]===0)$GLOBALS["trace"][]=["op"=>"new","id"=>spl_object_id($this),"raw"=>base64_encode($this->value),"argument"=>native($value)];}';
foreach ($names as $name) {
    $method = new \ReflectionMethod(\Illuminate\Support\Stringable::class, $name);
    $return = $method->hasReturnType() ? ': '.$method->getReturnType() : '';
    $parameters = in_array($name, ['__toString', 'jsonSerialize'], true) ? '' : '...$arguments';
    $arguments = $parameters === '' ? '[]' : '$arguments';
    $invoke = 'parent::'.$name.'(...'.$arguments.')';
    $body = $return === ': void' ? 'observe($this,"'.$name.'",'.$arguments.',function()use('.($parameters === '' ? '' : '$arguments').'){'.$invoke.';});' : 'return observe($this,"'.$name.'",'.$arguments.',fn()=>'.$invoke.');';
    if (str_starts_with($name, 'when') || in_array($name, ['unless', 'pipe', 'tap', 'replaceMatches'], true))
        $body = 'return observeCallbacks($this,"'.$name.'",$arguments,fn($arguments)=>parent::'.$name.'(...$arguments));';
    $declaration .= 'public function '.$name.'('.$parameters.')'.$return.'{'.$body.'}';
}
$declaration .= '}';
eval($declaration);
function comparable($value) {
    if ($value instanceof \Illuminate\Support\Stringable) return $value->referenceBytes();
    if (is_array($value)) return array_map(comparable(...), $value);
    return $value;
}
class StringableCases
{
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned Stringable equality failed.'); }
    public function assertNotSame($expected, $actual) { if ($expected === $actual) throw new \RuntimeException('Pinned Stringable inequality failed.'); }
    public function assertEquals($expected, $actual) { if (comparable($expected) != comparable($actual)) throw new \RuntimeException('Pinned Stringable loose equality failed.'); }
    public function assertTrue($actual) { $this->assertSame(true, $actual); }
    public function assertFalse($actual) { $this->assertSame(false, $actual); }
    public function assertNull($actual) { $this->assertSame(null, $actual); }
    public function assertInstanceOf($type, $actual) { if (!$actual instanceof $type) throw new \RuntimeException('Pinned Stringable type assertion failed.'); }
}
class_alias(StringableCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStringableTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Stringable;', 'use LaravelDotnetReference\\ObservedStringable as Stringable;', file_get_contents($argv[1].'/SupportStringableTest.php')));
require $replay;
$methods = ['testIsAscii', 'testIsUrl', 'testIsUuid', 'testIsUlid', 'testIsJson', 'testIsEmpty', 'testIsNotEmpty', 'testCounted', 'testPluralStudly', 'testPluralPascal', 'testTake', 'testTrim', 'testLtrim', 'testRtrim', 'testCanBeLimitedByWords', 'testUcwords', 'testDedup', 'testUcsplitOnStringable', 'testTrimmedOnlyWhereNecessary', 'testTitle', 'testHeadline', 'testApa', 'testLcfirst', 'testUcfirst', 'testConvertCase', 'testWordWrap', 'testPlural', 'testSingular', 'testWithoutWordsDoesntProduceError', 'testNewLine', 'testStartsWith', 'testDoesntStartWith', 'testEndsWith', 'testDoesntEndWith', 'testExcerpt', 'testBefore', 'testBeforeLast', 'testBetween', 'testBetweenFirst', 'testAfter', 'testAfterLast', 'testContains', 'testContainsAll', 'testDoesntContain', 'testSquish', 'testStart', 'testFinish', 'testIs', 'testIsWithMultilineStrings', 'testKebab', 'testChopStart', 'testChopEnd', 'testLower', 'testUpper', 'testLimit', 'testLength', 'testReplace', 'testReplaceArray', 'testReplaceFirst', 'testReplaceStart', 'testReplaceLast', 'testReplaceEnd', 'testRemove', 'testReverse', 'testSnake', 'testStudly', 'testPascal', 'testCamel', 'testCharAt', 'testSubstr', 'testSwap', 'testSubstrCount', 'testPosition', 'testSubstrReplace', 'testPadBoth', 'testPadLeft', 'testPadRight', 'testJsonSerialize', 'testMask', 'testRepeat', 'testWordCount', 'testWrap', 'testUnwrap', 'testGet', 'testExactly', 'testInitials', 'testNumbers', 'testArrayAccess', 'testToBase64', 'testFromBase64'];
$methods = [...$methods, 'testIsBlank', 'testIsNotBlank', 'testIsMatch', 'testTest', 'testUnless', 'testWhenContains', 'testWhenContainsAll', 'testWhenEndsWith', 'testWhenDoesntEndWith', 'testWhenExactly', 'testWhenNotExactly', 'testWhenIs', 'testWhenIsAscii', 'testWhenIsUuid', 'testWhenIsUlid', 'testWhenTest', 'testWhenStartsWith', 'testWhenDoesntStartWith', 'testWhenEmpty', 'testWhenNotEmpty', 'testWhenFalse', 'testWhenTrue', 'testUnlessTruthy', 'testUnlessFalsy', 'testPipe', 'testTap', 'testToInteger', 'testToFloat', 'testBooleanMethod', 'testExplode', 'testChunk', 'testMatch', 'testReplaceMatches', 'testBasename', 'testClassBasename', 'testDirname', 'testParseCallback', 'testStripTags', 'testToHtmlString', 'testScan', 'testAscii', 'testAsciiWithSpecificLocale', 'testTransliterate', 'testSlug', 'testMarkdown', 'testInlineMarkdown', 'testHash', 'testDump', 'testEncryptAndDecrypt', 'testToUri'];
$cases = [];
foreach ($methods as $name) {
    $trace = [];
    $test = new \Illuminate\Tests\Support\SupportStringableTest;
    $test->$name();
    $cases[] = ['source' => $name, 'events' => $trace];
}
$trace = [];
foreach ([null, true, false, 0, 123, 1.25, 1e15, 1e20, 1e-5, -0.0, new \Illuminate\Tests\Support\Fixtures\StringableObjectStub('stub')] as $value) {
    $instance = new ObservedStringable($value);
    $instance->value();
}
$cases[] = ['source' => 'scalarConstructors', 'events' => $trace];
$trace = [];
$instance = new ObservedStringable('prefix:');
(string) $instance->append(1.25, 1e15, true, false, null)->prepend(1e-5);
$cases[] = ['source' => 'scalarConcatenation', 'events' => $trace];
$trace = [];
$instance = new ObservedStringable('abc');
$instance[0] = 'X'; $instance[5] = 'Z'; $instance[-1]; isset($instance[-1]); isset($instance[-100]);
$copy = $instance->lower(); $instance[1] = 'Q'; (string) $copy; (string) $instance;
$binary = new ObservedStringable("\xff"); (string) $binary->toBase64()->fromBase64(true);
$cases[] = ['source' => 'byteOffsetsAndCopies', 'events' => $trace];
$trace = [];
$instance = new ObservedStringable('value');
foreach ([null, false, 0, 1.25, '', [], ['key' => 'value'], $instance] as $result) {
    $instance->whenExactly('value', fn($text, $condition) => $result);
    $instance->whenExactly('missing', fn() => 'wrong', fn($text, $condition) => $result);
}
$instance->when(fn($text) => $text->contains('val'), fn($text, $condition) => $text->upper());
$instance->whenContains('val', function ($text, $condition) { $text[0] = 'V'; });
(string) $instance;
$cases[] = ['source' => 'callbackResultMatrix', 'events' => $trace];
$trace = [];
foreach ([null, false, 0, 1.25, 'bar', new ObservedStringable('nested')] as $result) {
    (string) (new ObservedStringable('foo'))->pipe(fn($text) => $result);
}
$cases[] = ['source' => 'pipeResultMatrix', 'events' => $trace];
$conversions = [];
function conversion($kind, $bytes, $base = 10) {
    $text = new \Illuminate\Support\Stringable($bytes);
    $result = match ($kind) {
        'integer' => (string) $text->toInteger($base),
        'float' => base64_encode(pack('e', $text->toFloat())),
        'boolean' => $text->toBoolean() ? 'true' : 'false',
    };
    $GLOBALS['conversions'][] = ['kind' => $kind, 'raw' => base64_encode($bytes), 'base' => $base, 'result' => $result];
}
$inputs = ['', '0', '-0', '+0', '123', '-123', '+123', '078', '09', '0xff', '-0Xff', '+0x10', '0x', '0xG', '0b101', '-0B101', '0b2', '0o77', '077', '1e3', '1.9e2', '1e', '1e+', '.6', '-.6', '1_000', '1ab', 'zZ', 'true', " \t\n\r\v\f123", '9223372036854775807', '9223372036854775808', '-9223372036854775808', '-9223372036854775809', '18446744073709551616', '9223372036854775807.0', '1e1000', '-1e1000', "12\x0034", "\xff12", "12\xff34", '１２３'];
foreach ($inputs as $input) foreach ([-2147483648, ...range(-1, 38), 2147483647] as $base) conversion('integer', $input, $base);
foreach ([...$inputs, '-0.0', '-0e0', '1.7976931348623157e308', '1.7976931348623159e308', '2.2250738585072011e-308', '4.9406564584124654e-324', '2.4703282292062327e-324', '-1e-9999', 'nan', 'NAN', 'INF', '-Infinity'] as $input) conversion('float', $input);
foreach (['', '1', '0', 'true', 'TrUe', 'false', 'on', 'ON', 'off', 'yes', 'YeS', 'no', '2', '1.0', ' true ', "\ftrue\f", "\0true", 'trué'] as $input) conversion('boolean', $input);
for ($byte = 0; $byte < 256; $byte++) {
    foreach ([chr($byte).'12', '1'.chr($byte).'2', '12'.chr($byte)] as $input) {
        foreach ([0, 2, 10, 16] as $base) conversion('integer', $input, $base);
        conversion('float', $input);
    }
    foreach ([chr($byte).'TrUe', 'Tr'.chr($byte).'Ue', 'TrUe'.chr($byte)] as $input) conversion('boolean', $input);
}
$declared = [];
foreach ((new \ReflectionClass(\Illuminate\Support\Stringable::class))->getMethods(\ReflectionMethod::IS_PUBLIC) as $method)
    if (basename($method->getFileName()) === 'Stringable.php') $declared[] = $method->getName();
sort($declared);
restore_error_handler();
file_put_contents($argv[2], json_encode(['originalMethods' => $methods, 'declaredMethods' => $declared, 'phpEol' => base64_encode(PHP_EOL), 'phpPathStyle' => PHP_OS_FAMILY === 'Windows' ? 'Windows' : 'Unix', 'cases' => $cases, 'scalarConversions' => $conversions], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
