<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-pagination-counts'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original pagination tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned pagination runtime changed: '.$path);
require $argv[1].'/DatabaseEloquentSoftDeletesIntegrationTest.php';
class FixtureCountPagination extends Illuminate\Tests\Database\DatabaseEloquentSoftDeletesIntegrationTest { public function boot():void{$this->setUp();$this->createUsers();} }
class FixtureCountSmallUser extends Illuminate\Tests\Database\SoftDeletesTestUser { protected $perPage=1; }
class FixtureCountLimitedUser extends Illuminate\Tests\Database\SoftDeletesTestUser { protected static function booted():void{static::addGlobalScope('limit',static fn($query)=>$query->limit(1));} }
Illuminate\Support\Carbon::setTestNow('2000-01-01 00:00:00');(new FixtureCountPagination('testSoftDeletesAreNotRetrievedFromBuilderHelpers'))->boot();
for($id=3;$id<=6;$id++){$user=Illuminate\Tests\Database\SoftDeletesTestUser::create(['id'=>$id,'email'=>'user'.$id.'@example.com']);if($id===4)$user->delete();}
$loader=new Illuminate\Translation\ArrayLoader();$loader->addMessages('en','pagination',require __DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Translation/lang/en/pagination.php');$loader->addMessages('xx','pagination',['previous'=>'戻る','next'=>'次へ']);
Illuminate\Container\Container::getInstance()->instance('translator',new Illuminate\Translation\Translator($loader,'en'));
$db=Illuminate\Database\Capsule\Manager::connection();$db->enableQueryLog();$cases=[];
$emit=static function(string $kind,int $maximum,?int $size,int $page,string $name,?int $total=null,bool $customLabels=false)use($db,&$cases):void {
    Illuminate\Container\Container::getInstance()->make('translator')->setLocale($customLabels?'xx':'en');
    $query=match($kind){'small'=>FixtureCountSmallUser::query(),'limited'=>FixtureCountLimitedUser::query(),default=>Illuminate\Tests\Database\SoftDeletesTestUser::query()};
    if($kind==='all')$query->withTrashed();if($kind==='deleted')$query->onlyTrashed();
    $query->where('id','<=',$maximum)->orderBy('id')->select(['id','email'])->offset(999)->limit(7);$db->flushQueryLog();
    $p=$query->paginate($size,['id','email'],$name,$page,$total);$log=$db->getQueryLog();
    $cases[]=['kind'=>$kind,'maximum'=>$maximum,'perPage'=>$size,'page'=>$page,'name'=>$name,'total'=>$total,'labels'=>$customLabels,'array'=>$p->toArray(),'queries'=>count($log),'sql'=>$query->getQuery()->toSql()];
};
foreach(['live','all','deleted','small','limited'] as $kind) foreach([0,2,6] as $maximum) foreach([0,1,2,3] as $size) foreach([1,2,3,4] as $page) foreach(['page','comments'] as $name)$emit($kind,$maximum,$size,$page,$name);
foreach(['live','all','deleted','small','limited'] as $kind) foreach([0,2,6] as $maximum) foreach([0,1,9] as $total) foreach([1,2] as $size) foreach([1,3] as $page)$emit($kind,$maximum,$size,$page,'comments',$total);
foreach(['live','small','limited'] as $kind) foreach([2,6] as $maximum) $emit($kind,$maximum,null,1,'page');
$emit('live',6,1,2,'comments',null,true);
Illuminate\Support\Carbon::setTestNow();file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
