<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-cursor-pagination'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original model cursor tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned model cursor runtime changed: '.$path);
require $argv[1].'/DatabaseEloquentSoftDeletesIntegrationTest.php';
class FixtureModelCursorScenario extends Illuminate\Tests\Database\DatabaseEloquentSoftDeletesIntegrationTest {public function boot():void{$this->setUp();$this->createUsers();}}
class FixtureModelCursorSmall extends Illuminate\Tests\Database\SoftDeletesTestUser {protected $perPage=1;}
class FixtureModelCursorLimited extends Illuminate\Tests\Database\SoftDeletesTestUser {protected static function booted():void{static::addGlobalScope('limit',static fn($query)=>$query->limit(1));}}
Illuminate\Support\Carbon::setTestNow('2000-01-01 00:00:00');(new FixtureModelCursorScenario('testSoftDeletesAreNotRetrievedFromBuilderHelpers'))->boot();
$db=Illuminate\Database\Capsule\Manager::connection();$db->getSchemaBuilder()->table('users',static fn($table)=>$table->integer('priority')->default(0));
for($id=3;$id<=6;$id++){$user=Illuminate\Tests\Database\SoftDeletesTestUser::create(['id'=>$id,'email'=>'user'.$id.'@example.com']);if($id===4)$user->delete();}
for($id=1;$id<=6;$id++){$db->table('users')->where('id',$id)->update(['priority'=>intdiv($id-1,2)]);Illuminate\Tests\Database\SoftDeletesTestPost::create(['id'=>$id,'user_id'=>$id,'title'=>'post'.$id]);}
$db->enableQueryLog();$cases=[];
$emit=static function(string $kind,int $maximum,int $size,string $order,?int $offset=null)use($db,&$cases):void {
    $build=static function()use($db,$kind,$maximum,$order,$offset){
        $query=match($kind){'raw'=>$db->table('users'),'small'=>FixtureModelCursorSmall::query(),'limited'=>FixtureModelCursorLimited::query(),default=>Illuminate\Tests\Database\SoftDeletesTestUser::query()};
        if($kind==='all')$query->withTrashed();if($kind==='deleted')$query->onlyTrashed();if($kind==='eager')$query->with(['posts'=>static fn($posts)=>$posts->select(['id','user_id','title'])]);
        $query->where('id','<=',$maximum)->select(['id','email','priority']);
        if($order==='default'&&$kind==='raw')$query->orderBy('id');
        elseif($order==='qualified')$query->orderBy('users.id');
        elseif($order==='mixed')$query->orderBy('priority')->orderBy('id','desc');
        elseif($order==='alias')$query->selectRaw('(id + 10) as rank')->orderBy('rank');
        elseif($order==='date')$query->addSelect('created_at')->orderBy('created_at')->orderBy('id');
        if($offset!==null)$query->offset($offset);return $query;
    };
    $frames=[];$cursor=null;$last=null;
    $capture=static function($query,$page,$current,string $action)use($db,&$frames):void{$frames[]=['action'=>$action,'cursor'=>$current?->toArray(),'array'=>$page->toArray(),'options'=>$page->getOptions(),'queries'=>count($db->getQueryLog())];};
    for($step=0;$step<3;$step++){$query=$build();$db->flushQueryLog();$page=$query->cursorPaginate($size,['id','email','priority'],'after',$cursor);$capture($query,$page,$cursor,'next');$last=$page;$cursor=$page->nextCursor();if($cursor===null)break;}
    if(($cursor=$last->previousCursor())!==null){$query=$build();$db->flushQueryLog();$page=$query->cursorPaginate($size,['id','email','priority'],'after',$cursor);$capture($query,$page,$cursor,'previous');}
    $cases[]=['kind'=>$kind,'maximum'=>$maximum,'perPage'=>$size,'order'=>$order,'offset'=>$offset,'frames'=>$frames];
};
foreach(['raw','live','all','deleted','small','limited','eager'] as $kind) foreach([0,2,6] as $maximum) foreach([0,1,2] as $size) foreach(['default','qualified','mixed','alias'] as $order)$emit($kind,$maximum,$size,$order);
foreach(['raw','live'] as $kind) foreach(['qualified','mixed'] as $order)$emit($kind,6,2,$order,1);
$emit('date',6,1,'date');$emit('date',6,2,'date');
Illuminate\Support\Carbon::setTestNow();file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
