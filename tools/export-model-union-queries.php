<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-union-queries'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original model union tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned model union runtime changed: '.$path);
class FixtureUnionPost extends Illuminate\Database\Eloquent\Model {use Illuminate\Database\Eloquent\SoftDeletes; protected $table='test_posts'; public $timestamps=false;}
class FixtureUnionUser extends Illuminate\Database\Eloquent\Model {use Illuminate\Database\Eloquent\SoftDeletes; protected $table='test_users'; public $timestamps=false;}
class FixtureUnionLimitedUser extends FixtureUnionUser {protected static function booted():void{static::addGlobalScope('limit',static fn($query)=>$query->limit(1));}}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table test_posts (id integer primary key, title text, user_id integer, deleted_at text)');$db->statement('create table test_users (id integer primary key, name text, deleted_at text)');
foreach([[1,'A',2],[2,'B',1],[3,'bravo',3],[4,'charlie',4]] as [$id,$title,$user])$db->table('test_posts')->insert(['id'=>$id,'title'=>$title,'user_id'=>$user,'deleted_at'=>$id===3?'2000-01-01 00:00:00':null]);
foreach([[1,'A'],[2,'C'],[3,'alpha'],[4,'bravo']] as [$id,$name])$db->table('test_users')->insert(['id'=>$id,'name'=>$name,'deleted_at'=>$id===2?'2000-01-01 00:00:00':null]);
$db->enableQueryLog();$cases=[];
foreach(['live','all','deleted','limited','same'] as $shape) foreach([false,true] as $all) foreach(['asc','desc'] as $direction) foreach([1,2] as $size){
    $build=static function()use($shape,$all,$direction){
        $posts=FixtureUnionPost::query()->select('id','title as label','user_id as rank');
        $users=($shape==='limited'?FixtureUnionLimitedUser::query():FixtureUnionUser::query())->select('id','name as label','id as rank');
        if($shape==='all')$users->withTrashed();elseif($shape==='deleted')$users->onlyTrashed();
        elseif($shape==='same'){$posts->where('id','<=',2);$users=FixtureUnionPost::query()->select('id','title as label','user_id as rank')->where('id','>=',2);}
        return $posts->union($users,$all)->orderBy('label',$direction)->orderBy('rank',$direction)->orderBy('id',$direction);
    };
    $items=$build()->get()->toArray();$count=$build()->count();$baseItems=$build()->toBase()->get()->map(static fn($row)=>(array)$row)->all();
    $frames=[];$cursor=null;$capture=static fn($page,$cursor)=>['cursor'=>$cursor?->toArray(),'array'=>$page->toArray(),'queries'=>count($db->getQueryLog())];
    for($step=0;$step<10;$step++){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);$cursor=$page->nextCursor();if($cursor===null)break;}
    if(($cursor=$page->previousCursor())!==null){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);}
    $cases[]=['shape'=>$shape,'all'=>$all,'direction'=>$direction,'perPage'=>$size,'items'=>$items,'baseItems'=>$baseItems,'count'=>$count,'frames'=>$frames];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
