<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['paginator-options'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original pagination tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned pagination runtime changed: '.$path);
$loader=new Illuminate\Translation\ArrayLoader();$loader->addMessages('en','pagination',require __DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Translation/lang/en/pagination.php');Illuminate\Container\Container::getInstance()->instance('translator',new Illuminate\Translation\Translator($loader,'en'));
Illuminate\Pagination\Paginator::currentPageResolver(static fn($name)=>$name==='comments'?2:3);$cases=[];
$emit=static function(string $kind,array $items,int $total,int $size,?int $page,array $options=[],bool $mutate=false)use(&$cases):void {
    $p=$kind==='simple'?new Illuminate\Pagination\Paginator($items,$size,$page,$options):new Illuminate\Pagination\LengthAwarePaginator($items,$total,$size,$page,$options);$frames=[];
    $capture=static function(string $action)use($p,&$frames):void{$frames[]=['action'=>$action,'array'=>$p->toArray(),'options'=>$p->getOptions(),'range'=>$p->getUrlRange(3,1),'urlZero'=>$p->url(0),'fragment'=>$p->fragment(),'json'=>$p->toJson(),'pretty'=>$p->toPrettyJson()];};$capture('initial');
    if($mutate){$p->appends(['page'=>99,'comments'=>88,'5'=>'numeric','filter'=>['tag'=>['a b','日本']]]);$capture('append');$p->appends('5','direct');$capture('appendKey');$p->withPath('/changed///');$capture('path');$p->setPageName('comments');$capture('rename');$p->fragment('0');$capture('zeroFragment');$p->fragment('part');$capture('fragment');$p->through(static fn($item,$index)=>$index.':'.strtoupper($item));$capture('through');}
    $cases[]=['kind'=>$kind,'items'=>$items,'total'=>$total,'perPage'=>$size,'page'=>$page,'options'=>(object)$options,'frames'=>$frames];
};
foreach(['length','simple'] as $kind) foreach([0,1,4] as $count) foreach($kind==='simple'?[0]:[0,4,100] as $total) foreach([0,1,2,3] as $size) foreach([null,0,-1,1,2,50] as $page){$items=$count?array_map(static fn($i)=>'item'.$i,range(1,$count)):[];$emit($kind,$items,$total,$size,$page,['path'=>'http://website.com/test/','pageName'=>'comments','onEachSide'=>1]);}
foreach(['length','simple'] as $kind) foreach(['/', '', '//', '/path/#original', '/items?sort=asc'] as $path) foreach(['page','comments','','5'] as $name) foreach([null,'0','part'] as $fragment)$emit($kind,['item/1','item/2','item/3'],9,2,null,['path'=>$path,'pageName'=>$name,'query'=>['5'=>'first','page'=>77,'nil'=>null],'fragment'=>$fragment,'onEachSide'=>0],true);
$emit('length',['item1','item2','item3','item4'],4,2,2,['onEachSide'=>5]);$emit('length',[],0,2,1);
Illuminate\Pagination\Paginator::currentPageResolver(static fn()=>1);file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
