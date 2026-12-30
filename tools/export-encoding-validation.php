<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/encoding-reference.php';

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
    return ['samples' => array_map(base64_encode(...), $samples), 'encodings' => $rows, 'invalidNames' => $invalidNames];
});
file_put_contents($argv[2], json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
