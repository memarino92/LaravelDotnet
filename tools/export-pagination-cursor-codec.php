<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['pagination-cursor-codec'];
if(hash_file('sha256',$argv[1].'/CursorTest.php')!==$spec['files']['tests/Pagination/CursorTest.php']) throw new RuntimeException('Original cursor tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned cursor runtime changed: '.$path);
use Illuminate\Pagination\Cursor;
$snapshot=static fn(?Cursor $cursor)=>$cursor===null?null:['array'=>$cursor->toArray(),'encoded'=>$cursor->encode(),'next'=>(bool)$cursor->pointsToNextItems(),'previous'=>(bool)$cursor->pointsToPreviousItems()];$cases=[];
$emit=static function(array $parameters,bool $next,?string $float=null)use(&$cases,$snapshot):void {
    $cursor=new Cursor($parameters,$next);$encoded=$cursor->encode();$names=array_keys($parameters);
    $cases[]=['kind'=>'construct','parameters'=>(object)$parameters,'next'=>$next,'float'=>$float,'names'=>$names,'values'=>$cursor->parameters($names),'expected'=>$snapshot($cursor),'decoded'=>$snapshot(Cursor::fromEncoded($encoded))];
};
$seeds=[['id'=>422,'created_at'=>'2000-01-01 00:00:00'],['text'=>'日本語 👩‍💻 é / <>&'],['text'=>implode('',array_map(chr(...),range(0,127)))],['text'=>'literal \\u007F \\u00AB " / \\'],[5=>'first',0=>'second','plain'=>true],['list'=>[1,null,true,'日本'],'empty'=>[],'map'=>['a'=>'b']],['_pointsToNextItems'=>'shadow','id'=>7]];
foreach($seeds as $parameters) foreach([false,true] as $next)$emit($parameters,$next);
foreach([0x80,0xff,0x100,0x17f,0x2028,0x2029,0x3000,0x4e00,0x1f469,0x10ffff] as $point) foreach([false,true] as $next)$emit(['text'=>mb_chr($point,'UTF-8')],$next);
foreach([-0.0,1.0,1e-5,1e-4,1e16,1e17,1e20,1e-20,PHP_FLOAT_MIN,PHP_FLOAT_MAX,5e-324,M_PI,0.10000000000000002,1.2345678901234567] as $value) foreach([false,true] as $next)$emit(['value'=>$value],$next,bin2hex(pack('E',$value)));
$decode=static function($input)use(&$cases,$snapshot):void{$cases[]=['kind'=>'decode','input'=>$input,'expected'=>$snapshot(Cursor::fromEncoded($input))];};
foreach([null,123,1.5,false,true,[],(object)[],'','invalid'] as $input)$decode($input);
foreach(['not-json','"scalar"','null','[]','{}','{"id":422}'] as $json)$decode(base64_encode($json));
foreach([null,false,true,0,1,-1,'','0','false',[],[1],(object)[],(object)['x'=>1]] as $direction)$decode(base64_encode(json_encode(['id'=>422,'_pointsToNextItems'=>$direction])));
$decode(base64_encode('{"5":"first","0":"second","_pointsToNextItems":true}'));
$token=(new Cursor(['id'=>422]))->encode();foreach([$token,'!'.$token.'?',chunk_split($token,4," \r\n"),'==='.$token.'====',$token.'A',$token.'AA'] as $input)$decode($input);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
