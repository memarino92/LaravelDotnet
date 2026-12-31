<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29' || INTL_ICU_VERSION !== '77.1') throw new \RuntimeException('Transliteration requires pinned PHP 8.4.29 and ICU 77.1.');
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
$package = dirname((new \ReflectionClass(\voku\helper\ASCII::class))->getFileName(), 4);
foreach ($manifest['fixtures']['ascii-data']['files'] as $file => $hash)
    if (hash_file('sha256', $package.'/'.$file) !== $hash) throw new \RuntimeException('Installed portable-ascii differs from pin: '.$file);
foreach ([\Illuminate\Support\Str::class => 'Str.php', \Illuminate\Support\Stringable::class => 'Stringable.php'] as $class => $file)
    if (hash_file('sha256', (new \ReflectionClass($class))->getFileName()) !== hash_file('sha256', $argv[1].'/'.$file)) throw new \RuntimeException('Installed class differs from pin.');
$events = []; $api = 'text';
class ObservedTransliteration
{
    public static function transliterate($value, $unknown = '?', $strict = false) {
        $result = \Illuminate\Support\Str::transliterate($value, $unknown, $strict);
        $GLOBALS['events'][] = ['api' => $GLOBALS['api'], 'raw' => $value === null ? null : base64_encode($value), 'unknown' => $unknown === null ? null : base64_encode($unknown), 'strict' => $strict, 'result' => base64_encode($result)];
        return $result;
    }
}
class TransliterationCases { public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned transliteration assertion failed.'); } }
class_alias(TransliterationCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedTransliteration as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
foreach ($test::specialCharacterProvider() as $arguments) { $test->testTransliterate(...$arguments); $test->testTransliterateStrict(...$arguments); }
$test->testTransliterateOverrideUnknown();
$original = count($events); $api = 'raw';
$subjects = ['', 'ASCII', "\0\x01\x10\x13\x7f\t\r\n", 'äöü ÄÖÜ ß', 'A̧é i̇', 'Γειά σου κόσμε', '中文 日本語 한글', 'Добрый день', 'مرحبا بالعالم', '🙂🦄♔☢', "a\xc2\xa0b\xe2\x80\xafz", "\xff\xc3\xa9\xfe", "\xc0\xaf\xed\xa0\x80\xf4\x90\x80\x80", str_repeat('A', 65).'äöü', 'かな カナ ｶﾅ', 'ἄνθρωπος', 'כָּל־הָעוֹלָם', 'abc'."\xe2\x80\xaa".'def', 'क्ष हिन्दी ไทย', str_repeat('中文é가🙂',100)];
foreach ($subjects as $input) foreach (['?', null, '', 'H'] as $unknown) foreach ([false,true] as $strict) ObservedTransliteration::transliterate($input, $unknown, $strict);
for ($byte = 0; $byte < 256; $byte++) foreach (['?',null,''] as $unknown) foreach ([false,true] as $strict) ObservedTransliteration::transliterate(chr($byte).'é'.chr($byte).' x', $unknown, $strict);
foreach (glob($package.'/src/voku/helper/data/x*.php') as $file) {
    $base = hexdec(substr(basename($file), 1, -4)) * 256;
    for ($start = 0; $start < 256; $start += 16) {
        $text = '';
        for ($offset = $start; $offset < $start + 16; $offset++) if ($base + $offset < 0xd800 || $base + $offset > 0xdfff) $text .= mb_chr($base + $offset, 'UTF-8');
        foreach (['?',null,''] as $unknown) foreach ([false,true] as $strict) ObservedTransliteration::transliterate($text, $unknown, $strict);
    }
}
$seed = 0x12345678;
function transliterationRandom() { return $GLOBALS['seed'] = (1664525 * $GLOBALS['seed'] + 1013904223) & 0xffffffff; }
$tokens = ['é','ü','中文','か','क्ष','가','🙂',"\xff", "\0", 'A', ' ', "\xe2\x80\xaa", "\xc2\xa0", 'ⓐ', 'क'];
for ($i = 0; $i < 2048; $i++) {
    $text = ''; $length = transliterationRandom() % 30;
    for ($j = 0; $j < $length; $j++) $text .= $tokens[transliterationRandom() % count($tokens)];
    ObservedTransliteration::transliterate($text, ['?',null,''][transliterationRandom()%3], (bool)(transliterationRandom()%2));
}
foreach (['é','🎂',"\xff", "\0", '😀é', "\xffÜ"] as $unknown)
    foreach (['🎂','🎂','🎂🚧', 'é🎂', "\xff🎂", '🎂', '🎂é'] as $input)
        foreach ([false,true] as $strict) ObservedTransliteration::transliterate($input, $unknown, $strict);
file_put_contents($argv[2], json_encode(['phpVersion' => PHP_VERSION, 'icuVersion' => INTL_ICU_VERSION, 'originalMethods' => ['testTransliterate','testTransliterateStrict','testTransliterateOverrideUnknown'], 'originalAssertions' => $original, 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
