<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['subquery-sources'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original subquery-source tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned subquery-source runtime changed: '.$path);
class FixtureSourcePost extends Illuminate\Database\Eloquent\Model {protected $table='test_posts';protected $casts=['created_at'=>'datetime'];public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table test_posts (id integer primary key, user_id integer, title text, created_at text)');$db->statement('create table test_users (id integer primary key, name text, created_at text)');
for($id=1;$id<=6;$id++)$db->table('test_posts')->insert(['id'=>$id,'user_id'=>$id%2+1,'title'=>'Title '.$id,'created_at'=>sprintf('2000-01-01 00:%02d:00',$id)]);
foreach([1,2] as $id)$db->table('test_users')->insert(['id'=>$id,'name'=>'User '.$id,'created_at'=>'2000-01-01 00:00:00']);
$db->enableQueryLog();$cases=[];
foreach(['plain','bound','union','nested'] as $shape) foreach(['raw','model'] as $kind) foreach([false,true] as $joined) foreach(['latest','oldest'] as $direction) foreach([1,2,4] as $size){
    $build=static function()use($db,$shape,$kind,$joined,$direction){
        $source=$db->table('test_posts');
        if($shape==='bound')$source->where('id','>',1)->orderBy('id','desc')->limit(3);
        elseif($shape==='union')$source->where('id','<=',2)->unionAll($db->table('test_posts')->where('id','>',2));
        elseif($shape==='nested')$source=$db->query()->fromSub($source->where('id','>',1),'nested')->select('nested.*');
        $query=($kind==='model'?FixtureSourcePost::query():$db->query())->fromSub($source,'posts')->select('posts.*')->where('posts.id','<=',5);
        if($joined)$query->joinSub($db->table('test_users')->select('id','name')->where('id','>',0),'users','users.id','=','posts.user_id');
        return $query->$direction()->orderBy('posts.id');
    };
    $items=$build()->get()->map(static fn($row)=>$row instanceof Illuminate\Database\Eloquent\Model?$row->toArray():(array)$row)->all();$count=$build()->count();
    $frames=[];$cursor=null;$capture=static fn($page,$cursor)=>['cursor'=>$cursor?->toArray(),'array'=>$page->toArray(),'queries'=>count($db->getQueryLog())];
    for($step=0;$step<7;$step++){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);$cursor=$page->nextCursor();if($cursor===null)break;}
    if(($cursor=$page->previousCursor())!==null){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);}
    $cases[]=['shape'=>$shape,'kind'=>$kind,'joined'=>$joined,'direction'=>$direction,'perPage'=>$size,'items'=>$items,'count'=>$count,'frames'=>$frames];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
