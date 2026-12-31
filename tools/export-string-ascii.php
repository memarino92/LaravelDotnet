<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('ASCII fixtures require pinned PHP 8.4.29.');
foreach ([\Illuminate\Support\Str::class => 'Str.php', \Illuminate\Support\Stringable::class => 'Stringable.php'] as $class => $file)
    if (hash_file('sha256', (new \ReflectionClass($class))->getFileName()) !== hash_file('sha256', $argv[1].'/'.$file)) throw new \RuntimeException('Installed class differs from pin.');
$events = [];
class ObservedAscii
{
    public static function ascii($value, $language = 'en') {
        $result = \Illuminate\Support\Str::ascii($value, $language);
        $GLOBALS['events'][] = ['raw' => $value === null ? null : base64_encode($value), 'language' => $language, 'result' => base64_encode($result)];
        return $result;
    }
}
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
$package = dirname((new \ReflectionClass(\voku\helper\ASCII::class))->getFileName(), 4);
foreach ($manifest['fixtures']['ascii-data']['files'] as $file => $hash)
    if (hash_file('sha256', $package.'/'.$file) !== $hash) throw new \RuntimeException('Installed portable-ascii source differs from pin: '.$file);
ObservedAscii::ascii(null);
$maps = \voku\helper\ASCII::charsArray();
$merged = \voku\helper\ASCII::charsArrayWithSingleLanguageValues(false, false);
foreach ($merged as $key => $_) foreach (['en', 'not-a-language'] as $language) ObservedAscii::ascii((string)$key, $language);
foreach ($maps as $language => $map) foreach ($map as $key => $_) ObservedAscii::ascii((string)$key, $language);
$subjects = ['', 'plain ASCII', "\0\x01\x10\x13\x7f\t\r\n", 'äöü ÄÖÜ ß', 'A̧é i̇', 'Γειά σου κόσμε', '中文 日本語 한글', 'Добрый день', 'مرحبا بالعالم', '🙂🦄♔☢', "a\xc2\xa0b\xe2\x80\xafz", "\xff\xc3\xa9\xfe", "\xc0\xaf\xed\xa0\x80\xf4\x90\x80\x80", str_repeat('A', 65).'äöü', 'áx̧ñ'];
foreach ($subjects as $subject) foreach ([...array_keys($maps), '', 'EN', 'de-DE', 'de_AT', 'de-ch', 'xx', 'en-US', 'foo'] as $language) ObservedAscii::ascii($subject, $language);
for ($byte = 0; $byte < 256; $byte++) foreach (['en','de','unknown'] as $language) ObservedAscii::ascii(chr($byte).'é'.chr($byte).' x', $language);
$directory = dirname((new \ReflectionClass(\voku\helper\ASCII::class))->getFileName()).'/data';
foreach (glob($directory.'/x*.php') as $file) {
    $base = hexdec(substr(basename($file), 1, -4)) * 256;
    for ($start = 0; $start < 256; $start += 16) {
        $text = '';
        for ($offset = $start; $offset < $start + 16; $offset++) if ($base + $offset < 0xd800 || $base + $offset > 0xdfff) $text .= mb_chr($base + $offset, 'UTF-8');
        foreach (['en','unknown'] as $language) ObservedAscii::ascii($text, $language);
    }
}
$seed = 0x12345678;
function asciiRandom() { return $GLOBALS['seed'] = (1664525 * $GLOBALS['seed'] + 1013904223) & 0xffffffff; }
$keys = array_keys($merged);
for ($i = 0; $i < 2048; $i++) {
    $text = ''; $length = asciiRandom() % 30;
    for ($j = 0; $j < $length; $j++) $text .= $keys[asciiRandom() % count($keys)].(['', 'a', ' ', "\x01", "\xff"][asciiRandom()%5]);
    ObservedAscii::ascii($text, ['en', 'de', 'bg', 'xx', 'en-US'][asciiRandom()%5]);
}
file_put_contents($argv[2], json_encode(['phpVersion' => PHP_VERSION, 'portableAscii' => $manifest['dependencies']['portable-ascii']['commit'], 'cases' => $events], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
