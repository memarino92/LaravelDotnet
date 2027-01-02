<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['simple-paginator'];
if(hash_file('sha256',$argv[1].'/PaginatorTest.php')!==$spec['files']['tests/Pagination/PaginatorTest.php']) throw new RuntimeException('Original paginator tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned paginator runtime changed: '.$path);
use Illuminate\Pagination\Paginator;
$cases=[];
$emit=static function(array $items,int $perPage,?int $page,array $options=[],bool $mutate=false)use(&$cases):void {
    Paginator::currentPageResolver(static fn($name)=>$name==='comments'?2:3);
    $p=new Paginator($items,$perPage,$page,$options);$frames=[];
    $capture=static function(string $action)use($p,&$frames):void {$frames[]=['action'=>$action,'array'=>$p->toArray(),'options'=>$p->getOptions(),'hasMore'=>$p->hasMorePages(),'hasPages'=>$p->hasPages(),'first'=>$p->onFirstPage(),'last'=>$p->onLastPage(),'count'=>count($p),'range'=>$p->getUrlRange(3,1),'urlZero'=>$p->url(0),'fragment'=>$p->fragment(),'json'=>$p->toJson(),'pretty'=>$p->toPrettyJson()];};
    $capture('initial');
    if($mutate){$p->appends(['page'=>99,'comments'=>88,'filter'=>['tag'=>['a b','日本']],'empty'=>null]);$capture('append');$p->fragment('0');$capture('zeroFragment');$p->fragment('section');$capture('fragment');$p->setPageName('comments');$capture('rename');$p->hasMorePagesWhen(!$p->hasMorePages());$capture('toggle');$p->through(static fn($item,$index)=>$index.':'.strtoupper($item));$capture('through');$p->withPath('/changed///');$capture('path');}
    $cases[]=['items'=>$items,'perPage'=>$perPage,'page'=>$page,'options'=>(object)$options,'frames'=>$frames];
};
foreach([0,1,2,3,5] as $size) foreach([0,1,2,3] as $perPage) foreach([-1,0,1,2,null] as $page) foreach(['/', 'http://website.com/test/', '', '/items?sort=asc'] as $path) foreach(['page','comments'] as $name) {$items=$size?array_map(static fn($i)=>'item'.$i,range(1,$size)):[];$emit($items,$perPage,$page,['path'=>$path,'pageName'=>$name]);}
foreach(['/', '//', '/path/#original', '/items?sort=asc'] as $path) foreach([null,'','0','part'] as $fragment) $emit(['item/1','item/2','item/3'],2,2,['path'=>$path,'query'=>['q'=>'a b','page'=>77],'fragment'=>$fragment],true);
$emit(['item1','item2','item3'],3,1);$emit(['item3','item4','item5'],2,2);
Paginator::currentPageResolver(static fn()=>1);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
