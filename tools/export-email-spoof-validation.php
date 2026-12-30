<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
if (!extension_loaded('intl')) throw new \RuntimeException('Email spoof fixtures require PHP intl.');
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
$class = new \ReflectionClass(\Egulias\EmailValidator\Validation\Extra\SpoofCheckValidation::class);
if (hash_file('sha256', $class->getFileName()) !== $manifest['dependencies']['email-validator']['files']['src/Validation/Extra/SpoofCheckValidation.php']) throw new \RuntimeException('Installed spoof checker differs from pinned source.');
$catalog = json_decode(file_get_contents(__DIR__.'/../src/LaravelDotnet/Validation/unicode-scripts.json'), true, flags: JSON_THROW_ON_ERROR);
$cases = new Cases;
$translator = $cases->getIlluminateArrayTranslator();
foreach (['scripts', 'extensions'] as $group) {
    $seen = [];
    foreach ($catalog[$group] as [$start, $end, $scripts]) {
        if (isset($seen[$scripts])) continue;
        $seen[$scripts] = true;
        $sample = mb_chr($start, 'UTF-8');
        $cases->method = $group.':'.$scripts;
        foreach ([$sample.'@example.com', 'a'.$sample.'@example.com', $sample.'@'.$sample.'.'.$sample] as $value) {
            new RecordingValidator($translator, ['x' => $value], ['x' => 'email:spoof']);
            $cases->captureCurrent();
        }
    }
}
$cases->method = 'scriptCombinationMatrix';
foreach ([
    'test@example.com', 'admin@examрle.com', 'test👨‍💻@domain.com', 'tést@domain.com',
    '日本語@example.com', 'русский@example.com', 'русский@пример.рф', 'δοκιμή@παράδειγμα.δοκιμή',
    '日本語@日本語.日本語', '日本語한글@example.com', '日本語ひらがなカタカナ@example.com',
    '漢字ㄅㄆㄇ@example.com', '漢字한글@example.com', 'ひらがな한글@example.com',
    'aα@example.com', 'aа@example.com', 'aᎠ@example.com', 'aअ@example.com',
    "a\u{0301}@example.com", "a\u{30fc}@example.com", "a\u{064b}@example.com",
    "a\u{e000}@example.com", "a\u{10ffff}@example.com", 'not-an-email',
    "foo\n@example.com", str_repeat('a', 255).'@example.com', null, 123, false, []
] as $value) {
    foreach (['email:spoof', 'email:rfc,spoof', 'email:strict,spoof'] as $rule) {
        new RecordingValidator($translator, ['x' => $value], ['x' => $rule]);
        $cases->captureCurrent();
    }
}
file_put_contents($argv[2], json_encode(['cases' => $cases->rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
