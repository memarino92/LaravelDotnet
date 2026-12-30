<?php

// Record observable predicates, not the implementation tables from either library.
if (PHP_VERSION !== '8.4.29' || PCRE_VERSION !== '10.44 2024-06-07') throw new RuntimeException('Use the pinned PHP 8.4.29 / PCRE 10.44 reference runtime.');
$ranges=[];$start=0;$previous=0;$last=-1;$count=0;$digest=hash_init('sha256');$urlDigest=hash_init('sha256');$asciiEquivalents=[];
for($code=0;$code<=0x10ffff;$code++) {
    if($code>=0xd800&&$code<=0xdfff)continue;
    $text=mb_chr($code,'UTF-8');
    $letter=preg_match('/\pL/u',$text);$mark=preg_match('/\pM/u',$text);$number=preg_match('/\pN/u',$text);$symbol=preg_match('/\pS/u',$text);
    $flags=($letter||$mark?1:0)|($number?2:0)|($text!==mb_strtolower($text,'UTF-8')?4:0)|($text!==mb_strtoupper($text,'UTF-8')?8:0)
        |($letter?16:0)|($mark?32:0)|($symbol?64:0);
    $ascii=0;
    if($code>127&&preg_match('/[a-z]/iu',$text))foreach(range('a','z') as $candidate)if(preg_match('/'.$candidate.'/iu',$text)){$ascii=ord($candidate);$asciiEquivalents[$code]=$ascii;break;}
    hash_update($digest,chr($flags&15));hash_update($urlDigest,chr(($letter?1:0)|($mark?2:0)|($number?4:0)|($symbol?8:0)).chr($ascii));$count++;
    if($flags!==$previous||$code!==$last+1){if($previous)$ranges[]=[$start,$last,$previous];$start=$code;$previous=$flags;}
    $last=$code;
}
if($previous)$ranges[]=[$start,$last,$previous];
file_put_contents($argv[2],json_encode(['php'=>PHP_VERSION,'pcre'=>PCRE_VERSION,'scalarCount'=>$count,'sha256'=>hash_final($digest),'urlSha256'=>hash_final($urlDigest),
    'sourceHashes'=>['unicode_data.h'=>hash_file('sha256',$argv[1].'/unicode_data.h'),'pcre2_ucd.c'=>hash_file('sha256',$argv[1].'/pcre2_ucd.c')],
    'asciiCaseEquivalents'=>$asciiEquivalents,'ranges'=>$ranges],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
