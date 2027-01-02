<?php
require $argv[3];
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-output-wrapping'];
if(hash_file('sha256',$argv[1].'/OutputWrapperTest.php')!==$spec['files']['Tests/Helper/OutputWrapperTest.php']) throw new RuntimeException('Original output wrapper tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned wrapper runtime changed: '.$file);
require $argv[1].'/OutputWrapperTest.php';
use Symfony\Component\Console\Helper\OutputWrapper;
use Symfony\Component\Console\Tests\Helper\OutputWrapperTest;
$file=fopen($argv[2],'wb');fwrite($file,"{\"cases\":[\n");$first=true;
$emit=static function(string $text,int $width,bool $cut=false,string $break="\n",?string $expected=null) use($file,&$first): void {
    $result=(new OutputWrapper($cut))->wrap($text,$width,$break);
    if($expected!==null && $expected!==$result) throw new RuntimeException('Original provider expectation changed.');
    $row=['input'=>base64_encode($text),'width'=>$width,'cut'=>$cut,'break'=>$break,'result'=>base64_encode($result),'utf8'=>mb_check_encoding($text,'UTF-8')];
    fwrite($file,($first?'':",\n").json_encode($row,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR));$first=false;
};
try {
    foreach(OutputWrapperTest::textProvider() as [$text,$width,$cut,$expected]) $emit($text,$width,$cut,expected:$expected);
    $texts=['','one two three','November',"one \r\n\r\ntwo","one\rtwo e\u{301}",'<info>one</info> https://example.com/ two','日本語テキスト','a日本b','<info>日本語</info>','a👍🏽x','a👩‍💻b','👩‍💻❤️‍🔥',"e\u{301}e\u{301}x",'<info>🇵🇱x</info>','বাংলা বাংলা',"\u{1100}\u{1100}\u{1161}x","aaaa\u{FDD0}bbbb","\u{FDD0}日本",'aaaa\<b','aaaa\</b\>c','Expected array\<int\> here','Unexpected \</foo\> tag','<info>a\<b</info> c','<href=https://example.com>abcdefghijklmnopqrstuvwxyz</> end','a<info>b</info>https://symfony.com/doc',"See https://symfony.com/doc\n\nfor more","Lorem \xB3 ipsum","Lorem \xF0\x9F","\xB3\<b", "\xC0\xAF text", "\xED\xA0\x80 text", "\xF4\x90\x80\x80 text", "\xE2\x82 text", "\u{F0000}<info>x</info>\u{F0001} end"];
    foreach($texts as $text) foreach([0,1,2,3,4,5,8,12,20,80,150,5000,100000] as $width) foreach([false,true] as $cut) foreach(["\n",'<br>','$1'," \n"] as $break) $emit($text,$width,$cut,$break);
    foreach(['<info>'.str_repeat('word ',10000).'</info>',str_repeat('array\<int\> ',10000),'<info>foo</info> <a'.str_repeat(' \<b\>',10000)] as $text) foreach([false,true] as $cut) $emit($text,120,$cut);
    fwrite($file,"\n]}\n");
} finally {fclose($file);}
