<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/encoding-reference.php';
if (hash_file('sha256', (new \ReflectionClass(\Illuminate\Validation\Concerns\ReplacesAttributes::class))->getFileName()) !== hash_file('sha256', $argv[1].'/ReplacesAttributes.php')) throw new \RuntimeException('Installed encoding message replacer differs from pinned source.');

// File content must be checked even when the bytes are NUL/whitespace; ordinary string fields skip blank values.
class EncodingReferenceFile extends \Symfony\Component\HttpFoundation\File\File
{
    public function __construct(private string $bytes) { parent::__construct(__FILE__); }
    public function getContent(): string { return $this->bytes; }
}

$result = withEncodingDeprecations(static function () {
    $samples = ['', 'A', 'Hello World!', "\x00\x11\x00\x00", "\xff\xfe\x41\x00", "\xfe\xff\x00\x41", "\xff\xfe\x00\x00\x41\x00\x00\x00",
        "\x00\x00\xfe\xff\x00\x00\x00\x41", "\xd8\x00", "\x00\xd8", "\xdc\x00", "\x00\xdc", "\xd8\x00\xdc\x00", "\x00\xd8\x00\xdc",
        "\x00\x00\xd8\x00", "\x00\xd8\x00\x00", "\x00\x00\xdf\xff", "\x00\x10\xff\xff", "\x00\x11\x00\x00", "\xff\xff\xff\xfe", "\xff\xff\xff\xff", "\x7f\xff\xff\xff", "\x80\x00\x00\x00", "\xff\xff\xff\x7f",
        "\xc0\x80", "\xed\xa0\x80", "\xf4\x8f\xbf\xbf", "\xf4\x90\x80\x80", "\xf0\x28\x8c\x28",
        '+', '+-', '+!', '+A', '+AA', '+AAA', '+AAA-', '+AAAA-', '+AEI-', '+ACs-', '+AAB-', '+AAD-', '+AAE-', '+AAA==', '+2AA-', '+3AA-', '+2ADcAA-', '+/v8-', '+//8-', '+AAA!',
        '&', '&-', '&!', '&A', '&AAA-', '&AGE-', '&ACY-', '&AAB-', '&AAD-', '&AAE-', '&2AA-', '&3AA-', '&2ADcAA-', '&/v8-', '&,v8-', '&,,8-', '&AAA!',
        'A=A', '====', "A\nB", "=\xff", 'begin 644 test'."\n".'!00``'."\n`\nend\n", '&invalid;', 'quoted=0Avalue',
        '~', '~~', '~{', '~}', "~\n", "~\r\n", '~{VP~}', '~{VP', '~{~}', "~{\x7f~}", '~{~', '~{~~', '~{~{', "~{~\n", "~{~\r\n", '~{ ', '~{!', '~{!!', '~{!!~{', '~{!!~}', '~{!~', '~{!~}',
        "\x1b", "\x1b\x24", "\x1b\x24\x42", "\x1b\x28\x42",
        "\x1b\x24\x42\x24\x22\x1b\x28\x42", "\x1b\x24\x28\x44\x30\x21\x1b\x28\x42", "\x1b\x28\x49\x21\x1b\x28\x42",
        "\x0e\x21\x0f", "\x1b\x24\x29\x43\x0e\x30\x21\x0f", "\x1b\x24\x47\x21\x0f", "\x1b\x24\x47\x21", "\x8f\xa1\xa1", "\x8e\xa1\xa1\xa1",
        "\x81\x30\x81\x30", "\xfe\x39\xfe\x39"];
    for ($i = 0; $i < 256; $i++) $samples[] = chr($i);
    for ($i = 0; $i < 128; $i++) $samples[] = substr(hash('sha256', 'encoding-validation-'.$i, true), 0, 1 + $i % 16);
    foreach (encodingNames() as $name)
        foreach (['日本語', '漢字', '한국어', 'é', '✌️', '🙂', 'Hello', "\0"] as $text) $samples[] = mb_convert_encoding($text, $name, 'UTF-8');
    foreach (encodingNames() as $name) $samples[] = mb_convert_encoding(str_repeat("日本語 漢字 한국어 é 🙂\r\n", 140), $name, 'UTF-8');
    $samples = array_values(array_unique($samples, SORT_STRING));
    $rows = [];
    $translator = new Translator(new ArrayLoader, 'en');
    foreach (encodingNames() as $name) {
        $valid = str_repeat("\0", (count($samples) + 7) >> 3);
        foreach ($samples as $index => $bytes) {
            $validator = new RecordingValidator($translator, ['value' => new EncodingReferenceFile($bytes)], ['value' => 'encoding:'.$name]);
            if ($validator->passes()) setEncodingBit($valid, $index);
            elseif ($validator->messages()->all() !== ['validation.encoding']) throw new \RuntimeException('Unexpected encoding failure message.');
        }
        $rows[] = ['name' => $name, 'valid' => base64_encode($valid)];
    }
    $invalidNames = [];
    $nullNameDeprecations = 0;
    set_error_handler(static function ($severity, $message) use (&$nullNameDeprecations) {
        if ($severity !== E_DEPRECATED || !str_starts_with($message, 'mb_strtolower(): Passing null to parameter #1')) return false;
        $nullNameDeprecations++;
        return true;
    });
    try { foreach (['FOOBAR', 'utf8', 'UTF8', 'US-ASCII', 'ISO8859-1', 'Latin1', 'Windows-1252 ', ' UTF-8', '', 'KOI8-R'] as $name) {
        try {
            $validator = new RecordingValidator($translator, ['value' => 'A'], ['value' => 'encoding:'.$name]);
            $validator->passes();
            $invalidNames[] = ['name' => $name, 'exception' => null];
        } catch (\Throwable $exception) { $invalidNames[] = ['name' => $name, 'exception' => get_class($exception), 'message' => $exception->getMessage()]; }
    } } finally { restore_error_handler(); }
    if ($nullNameDeprecations !== 1) throw new \RuntimeException('Expected one empty-parameter upstream deprecation.');
    // Combine independent escape/data tokens rather than deriving expected results from the generated transition model.
    $tokens = ["\x0e", "\x0f", "\x1b(B", "\x1b(H", "\x1b(J", "\x1b(I", "\x1b\x24@", "\x1b\x24B", "\x1b\x24(@", "\x1b\x24(B", "\x1b\x24(D",
        "\x1b\x24(O", "\x1b\x24(P", "\x1b\x24(Q", "\x1b\x24(?", "\x1b\x24)C", "\x1b\x24E", "\x1b\x24F", "\x1b\x24G", "\x1b\x24O", "\x1b\x24P", "\x1b\x24Q",
        'A', ' ', "\0", "\xa1", '!!', '0!', "\x7f\x7f", "\x81\x40", "\xff", "\x1b", "\x1b\x24"];
    $modeSamples = [''];
    foreach ($tokens as $a) {
        $modeSamples[] = $a;
        foreach ($tokens as $b) {
            $modeSamples[] = $a.$b;
            foreach ($tokens as $c) $modeSamples[] = $a.$b.$c;
        }
    }
    $modeSamples = array_values(array_unique($modeSamples, SORT_STRING));
    $modeRows = [];
    foreach (['SJIS-Mobile#SOFTBANK', 'JIS', 'ISO-2022-JP', 'ISO-2022-JP-MS', 'ISO-2022-KR', 'ISO-2022-JP-2004', 'ISO-2022-JP-MOBILE#KDDI', 'CP50220', 'CP50221', 'CP50222'] as $name) {
        $bits = str_repeat("\0", (count($modeSamples) + 7) >> 3);
        foreach ($modeSamples as $index => $bytes) if (mb_check_encoding($bytes, $name)) setEncodingBit($bits, $index);
        $modeRows[] = ['name' => $name, 'valid' => base64_encode($bits)];
    }
    return ['samples' => array_map(base64_encode(...), $samples), 'encodings' => $rows, 'invalidNames' => $invalidNames,
        'modeSamples' => array_map(base64_encode(...), $modeSamples), 'modeEncodings' => $modeRows];
});
file_put_contents($argv[2], json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
