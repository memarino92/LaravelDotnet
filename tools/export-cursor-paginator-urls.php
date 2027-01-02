<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['cursor-paginator-urls'];
if(hash_file('sha256',$argv[1].'/CursorPaginatorTest.php')!==$spec['files']['tests/Pagination/CursorPaginatorTest.php']) throw new RuntimeException('Original cursor paginator tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned cursor paginator runtime changed: '.$path);
use Illuminate\Pagination\{Cursor,CursorPaginator,Paginator};
Paginator::queryStringResolver(static fn()=>['cursor'=>'host cursor','after'=>'host after','host'=>'a b']);$cases=[];
$emit=static function(array $items,int $size,?bool $direction,array $options=[],bool $mutate=false)use(&$cases):void {
    $cursor=$direction===null?null:new Cursor(['id'=>5],$direction);$p=new CursorPaginator($items,$size,$cursor,$options);$frames=[];
    $capture=static function(string $action)use($p,&$frames):void{$frames[]=['action'=>$action,'array'=>$p->toArray(),'options'=>$p->getOptions(),'emptyUrl'=>$p->url(null),'hasPages'=>$p->hasPages(),'hasMore'=>$p->hasMorePages(),'first'=>$p->onFirstPage(),'last'=>$p->onLastPage(),'fragment'=>$p->fragment(),'pretty'=>$p->toPrettyJson()];};$capture('initial');
    if($mutate){$p->appends(['cursor'=>99,'after'=>88,5=>'numeric','filter'=>['tag'=>['a b','日本']]]);$capture('append');$p->withPath('/changed///');$capture('path');$p->setCursorName('after');$capture('rename');$p->withQueryString();$capture('hostQuery');$p->fragment('0');$capture('zeroFragment');$p->fragment('part');$capture('fragment');$p->through(static function($item){$item['id']+=2;return $item;});$capture('through');}
    $cases[]=['items'=>$items,'perPage'=>$size,'direction'=>$direction,'options'=>(object)$options,'frames'=>$frames];
};
$options=[[],['path'=>'http://website.com/test/','parameters'=>['id']],['path'=>'/items?sort=asc','cursorName'=>'after','parameters'=>['users.id'],'query'=>['cursor'=>'old','after'=>'stale','q'=>'a b'],'fragment'=>'part'],['path'=>'/path/#original','cursorName'=>'5','parameters'=>['id'],'query'=>[5=>'first'],'fragment'=>'0']];
foreach([null,false,true] as $direction) foreach([0,1,2,3,5] as $count) foreach([0,1,2,3] as $size) foreach($options as $settings){$items=$count?array_map(static fn($id)=>['id'=>$id],range(1,$count)):[];if($direction===false)$items=array_reverse($items);$emit($items,$size,$direction,$settings);}
foreach([null,false,true] as $direction) foreach($options as $settings)$emit([['id'=>4],['id'=>5],['id'=>6]],2,$direction,$settings,true);
foreach([null,false,true] as $direction)$emit([['id'=>'日本/'],['id'=>null],['id'=>'<info>']],1,$direction,['path'=>'/unicode/','parameters'=>['id']]);
Paginator::queryStringResolver(static fn()=>null);file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
