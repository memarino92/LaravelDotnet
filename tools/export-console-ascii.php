<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29' || PHP_OS_FAMILY!=='Windows' || INTL_ICU_VERSION!=='77.1') throw new RuntimeException('Pinned Windows PHP 8.4.29 / ICU 77.1 required.');
ini_set('memory_limit','256M'); set_time_limit(60);
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['dependencies']['symfony-string'];
foreach ($spec['files'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/symfony/string/'.$file)!==$hash) throw new RuntimeException('Pinned Symfony String source changed: '.$file);
$map=(new ReflectionClass(Symfony\Component\String\AbstractUnicodeString::class))->getConstant('TRANSLIT');
foreach ($map as $key=>$value) if (mb_strlen($key,'UTF-8')!==1) throw new RuntimeException('Expected single-codepoint transliteration keys.');
$fallback=[]; $locale=setlocale(LC_CTYPE,0);
try {
    setlocale(LC_CTYPE,'C');
    for ($code=128;$code<=0x10ffff;$code++) {
        if ($code>=0xd800 && $code<=0xdfff) continue;
        $character=mb_chr($code,'UTF-8'); $value=(string) @iconv('UTF-8','ASCII//TRANSLIT',$character);
        $value=strlen($value)>1 ? ltrim($value,"'`\"^~") : ($value!=='' ? $value : '?');
        if ($value!=='?') $fallback[(string)$code]=$value;
    }
} finally { setlocale(LC_CTYPE,$locale); }
file_put_contents($argv[2],json_encode(['reference'=>'Symfony String '.$spec['release'].' '.$spec['commit'].'; Windows PHP 8.4.29 iconv in C locale; ICU 77.1 Any-Latin fallback (Any-Latin/BGN unavailable).','map'=>$map,'fallback'=>$fallback],JSON_PRETTY_PRINT|JSON_UNESCAPED_UNICODE|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
