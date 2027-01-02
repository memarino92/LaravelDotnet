<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-helper'];
if(hash_file('sha256',$argv[1].'/HelperTest.php')!==$spec['files']['Tests/Helper/HelperTest.php']) throw new RuntimeException('Original helper tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned helper runtime changed: '.$file);
require $argv[1].'/HelperTest.php';
use Symfony\Component\Console\Helper\Helper;
use Symfony\Component\Console\Tests\Helper\HelperTest;
$cases=[];
foreach(HelperTest::formatTimeProvider() as [$seconds,$expected,$precision]) $cases[]=['operation'=>'time','seconds'=>$seconds,'precision'=>$precision,'result'=>Helper::formatTime($seconds,$precision)];
foreach([-172801.123,-60,-1,-0.001,0.0009,0.001,1.999,59.999,60.001,7201.123,1e20,1e30] as $seconds) foreach([-1,0,1,2,3,5,8] as $precision) $cases[]=['operation'=>'time','seconds'=>$seconds,'precision'=>$precision,'result'=>Helper::formatTime($seconds,$precision)];
foreach([PHP_INT_MIN,-1073741824,-1572864,-1536,-1,0,1,1023,1024,1536,1048575,1048576,1310720,1073741824,PHP_INT_MAX] as $memory) $cases[]=['operation'=>'memory','memory'=>$memory,'result'=>Helper::formatMemory($memory)];
foreach(HelperTest::decoratedTextProvider() as [$text]) $cases[]=['operation'=>'decoration','input'=>base64_encode($text),'result'=>Helper::removeDecoration(new Symfony\Component\Console\Formatter\OutputFormatter(true),$text)];
$texts=[];
foreach(HelperTest::lengthProvider() as [$expected,$text]) $texts[]=$text??'';
foreach(HelperTest::substrProvider() as [$expected,$text]) $texts[]=$text??'';
$texts=array_values(array_unique(array_merge($texts,['日本語','👩‍💻','🇨🇦','❤︎','❤️','école',"\e[32mgreen\e[39m",'a😀日b',"a\n\n\tb"])));
$capture=function($text,$encoding=null) use (&$cases) {
    $base=['input'=>base64_encode($text),'encoding'=>$encoding,'utf8'=>mb_check_encoding($text,'UTF-8')];
    $cases[]=$base+['operation'=>'length','result'=>Helper::length($text)]; $cases[]=$base+['operation'=>'width','result'=>Helper::width($text)];
    foreach([-5,-1,0,1,5] as $from) foreach([null,-2,0,1,3] as $length) $cases[]=$base+['operation'=>'substring','from'=>$from,'length'=>$length,'result'=>base64_encode(Helper::substr($text,$from,$length))];
    if($encoding===null && $base['utf8']) foreach([-2,-1,0,1,2,4,7] as $width) $cases[]=$base+['operation'=>'prefix','width'=>$width,'result'=>base64_encode(Helper::substrToWidth($text,$width))];
};
foreach($texts as $text) $capture($text);
$previous=mb_detect_order(); mb_detect_order(['SJIS','UTF-8']);
try { $capture("\x82\xA0\x82\xA2",'SJIS'); } finally { mb_detect_order($previous); }
file_put_contents($argv[2],json_encode(['reference'=>'Unchanged Symfony HelperTest providers and native Unicode/byte/legacy-encoding comparisons.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
