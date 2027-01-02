<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['database-simple-pagination'];
if(hash_file('sha256',$argv[1].'/DatabaseEloquentSoftDeletesIntegrationTest.php')!==$spec['files']['tests/Database/DatabaseEloquentSoftDeletesIntegrationTest.php']) throw new RuntimeException('Original soft-delete tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned query runtime changed: '.$path);
require $argv[1].'/DatabaseEloquentSoftDeletesIntegrationTest.php';
class FixtureSimplePagination extends Illuminate\Tests\Database\DatabaseEloquentSoftDeletesIntegrationTest {
    public function boot():void{$this->setUp();$this->createUsers();}
}
class FixtureSmallPageUser extends Illuminate\Tests\Database\SoftDeletesTestUser { protected $perPage=1; }
class FixtureLimitedPageUser extends Illuminate\Tests\Database\SoftDeletesTestUser {
    protected static function booted():void { static::addGlobalScope('limit',static fn($query)=>$query->limit(1)); }
}
Illuminate\Support\Carbon::setTestNow('2000-01-01 00:00:00');
(new FixtureSimplePagination('testSoftDeletesAreNotRetrievedFromBuilderHelpers'))->boot();
for($id=3;$id<=6;$id++){$user=Illuminate\Tests\Database\SoftDeletesTestUser::create(['id'=>$id,'email'=>'user'.$id.'@example.com']);if($id===4)$user->delete();}
$db=Illuminate\Database\Capsule\Manager::connection();$db->enableQueryLog();$cases=[];
foreach(['raw','live','all','deleted','small','limited'] as $kind) foreach([2,6] as $maximum) foreach([0,1,2,3] as $perPage) foreach([1,2,3,4] as $page) foreach(['page','comments'] as $name){
    $query=match($kind){'raw'=>$db->table('users'),'small'=>FixtureSmallPageUser::query(),'limited'=>FixtureLimitedPageUser::query(),default=>Illuminate\Tests\Database\SoftDeletesTestUser::query()};
    if($kind==='all')$query->withTrashed();if($kind==='deleted')$query->onlyTrashed();
    $query->where('id','<=',$maximum)->orderBy('id')->select(['id','email']);$db->flushQueryLog();
    $p=$query->simplePaginate($perPage,['id','email'],$name,$page);$log=$db->getQueryLog();
    $cases[]=['kind'=>$kind,'maximum'=>$maximum,'perPage'=>$perPage,'page'=>$page,'name'=>$name,'array'=>$p->toArray(),'options'=>$p->getOptions(),'queries'=>count($log),'sql'=>$log[0]['query'],'bindings'=>$log[0]['bindings']];
}
Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
