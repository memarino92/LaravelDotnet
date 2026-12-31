<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Slug fixtures require pinned PHP 8.4.29.');
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
$package = dirname((new \ReflectionClass(\voku\helper\ASCII::class))->getFileName(), 4);
foreach ($manifest['fixtures']['ascii-data']['files'] as $file => $hash)
    if (hash_file('sha256', $package.'/'.$file) !== $hash) throw new \RuntimeException('Installed portable-ascii differs from pin: '.$file);
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName()) !== hash_file('sha256', $argv[1].'/Str.php')) throw new \RuntimeException('Installed Str differs from pin.');
$events = []; $diagnostics = [];
set_error_handler(static function ($severity, $message) { $GLOBALS['diagnostics'][] = $message; return true; });
function slugWire($value) {
    if (is_string($value)) return ['raw' => base64_encode($value)];
    if (is_array($value)) return ['array' => array_map(__NAMESPACE__.'\\slugWire', array_values($value))];
    return $value;
}
class ObservedSlug
{
    public static function slug($value, $separator = '-', $language = 'en', $dictionary = ['@' => 'at']) {
        $GLOBALS['diagnostics'] = [];
        $result = \Illuminate\Support\Str::slug($value, $separator, $language, $dictionary);
        $entries = [];
        foreach ($dictionary as $key => $item) $entries[] = ['key' => base64_encode((string)$key), 'value' => slugWire($item)];
        $GLOBALS['events'][] = ['operation' => 'slug', 'raw' => $value === null ? null : base64_encode($value), 'separator' => base64_encode($separator), 'language' => $language, 'dictionary' => $entries, 'result' => base64_encode($result), 'diagnostics' => $GLOBALS['diagnostics']];
        return $result;
    }
    public static function ascii($value) {
        $result = \Illuminate\Support\Str::ascii($value);
        $GLOBALS['events'][] = ['operation' => 'ascii', 'raw' => $value === null ? null : base64_encode($value), 'result' => base64_encode($result)];
        return $result;
    }
    public static function isAscii($value) {
        $result = \Illuminate\Support\Str::isAscii($value);
        $GLOBALS['events'][] = ['operation' => 'isAscii', 'raw' => $value === null ? null : base64_encode($value), 'result' => $result];
        return $result;
    }
}
class SlugCases {
    public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned slug assertion failed.'); }
    public function assertTrue($value) { $this->assertSame(true, $value); }
}
class_alias(SlugCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedSlug as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testSlug(); $test->testAsciiNull();
$original = count($events);
$subjects = ['', 'hello world', 'hello__--world', 'user@host', '500--$----bill', 'ä ö ü Ä Ö Ü', 'سلام دنیا', 'أحمد@المدرسة', '中文 日本語', 'A̧é i̇', 'K Ａ ① Ⅳ', 'éüá', "\xffa\xc3\xbc", "a\0b\t\n c", 'Alpha--Beta', '$0-$1-${0}', '\\a..z\\', 'foo_at_bar', 'áḃ c', str_repeat('a', 65).'Ü'];
$separators = ['-', '_', '', '--', ':', '/', '.', '..', 'a..z', ' ', '$0', '$1', '${0}', '\\0', '\\1', '\\', 'é', 'Ü', '[]', '!', '#', "\0", "\xff", "\xc3", "\xe2\x80\x8b"];
foreach ($subjects as $input) foreach ($separators as $separator) foreach (['en', 'de', null, '', '0', 'xx'] as $language) ObservedSlug::slug($input, $separator, $language);
$dictionaries = [[], ['@'=>'at'], ['a'=>'ab','b'=>'c'], ['ab'=>'x','a'=>'y'], ['@'=>'في'], ['$'=>'dollar'], [''=> 'empty'], [0=>'zero',1=>'one'], ['@'=>null], ['@'=>false], ['@'=>true], ['@'=>12.5], ['@'=>[]], ['@'=>"\xff"], ['a'=>'$0','@'=>'\\1']];
foreach (['user@host','a b ab @ $ 0 1','أحمد@المدرسة','a--@--b',''] as $input)
    foreach (['-','', '$0','é'] as $separator) foreach (['en',null] as $language) foreach ($dictionaries as $dictionary) ObservedSlug::slug($input,$separator,$language,$dictionary);
for ($byte = 0; $byte < 256; $byte++) foreach (['en',null] as $language) {
    ObservedSlug::slug(chr($byte).'é-a_@ b'.chr($byte), '-', $language);
    ObservedSlug::slug('a b-a_b@c', chr($byte), $language);
}
$seed = 0x12345678;
function slugRandom() { return $GLOBALS['seed'] = (1664525 * $GLOBALS['seed'] + 1013904223) & 0xffffffff; }
$tokens = ['é','Ü','中文','a','A','@','-','_',' ',"\xff","\0",'K','①',"\xc2\xa0"];
for ($i = 0; $i < 2048; $i++) {
    $input = ''; $length = slugRandom() % 30;
    for ($j=0;$j<$length;$j++) $input .= $tokens[slugRandom()%count($tokens)];
    ObservedSlug::slug($input,$separators[slugRandom()%count($separators)],['en','de',null,'xx'][slugRandom()%4],$dictionaries[slugRandom()%count($dictionaries)]);
}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalMethods'=>['testSlug','testAsciiNull'],'originalAssertions'=>$original,'cases'=>$events],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
