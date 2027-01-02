<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['union-cursor-queries'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original union cursor tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned union runtime changed: '.$path);
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table test_posts (id integer primary key, title text, user_id integer)');$db->statement('create table test_users (id integer primary key, name text)');
foreach([[1,'A',2],[2,'B',1],[3,'bravo',3],[4,'charlie',4]] as [$id,$title,$user])$db->table('test_posts')->insert(['id'=>$id,'title'=>$title,'user_id'=>$user]);
foreach([[1,'A'],[2,'C'],[3,'alpha'],[4,'bravo']] as [$id,$name])$db->table('test_users')->insert(['id'=>$id,'name'=>$name]);
$db->enableQueryLog();$cases=[];
foreach(['plain','alias','expression','bounds','nested','binding'] as $shape) foreach([false,true] as $all) foreach(['asc','desc'] as $direction) foreach([1,2,4] as $size){
    $build=static function()use($db,$shape,$all,$direction){
        $posts=$db->table('test_posts')->select('id','title as label','user_id as rank');$users=$db->table('test_users')->select('id','name as label','id as rank');
        if($shape==='plain'){$posts->where('user_id','<=',2);$users=$db->table('test_posts')->select('id','title as label','user_id as rank')->where('user_id','>=',2);}
        elseif($shape==='expression'){$posts->select('id','user_id as rank')->selectRaw('UPPER(title) as label');$users->select('id','id as rank')->selectRaw('UPPER(name) as label');}
        elseif($shape==='bounds'){$posts->orderBy('id','desc')->limit(2);$users->limit(2);}
        elseif($shape==='nested'){$users->where('id','<=',2)->unionAll($db->table('test_users')->select('id','name as label','id as rank')->where('id','>',2));}
        elseif($shape==='binding'){$posts->selectRaw('? as marker',['posts'])->where('id','<=',3);$users->selectRaw('? as marker',['users'])->where('id','>=',2);}
        $posts->union($users,$all);
        if($shape==='bounds')$posts->limit(3)->offset(1);
        return $posts->orderBy('label',$direction)->orderBy('rank',$direction)->orderBy('id',$direction);
    };
    $query=$build();$items=$query->get()->map(static fn($row)=>(array)$row)->all();$count=$build()->count();$paginationCount=$build()->getCountForPagination();
    $frames=[];$cursor=null;$capture=static fn($page,$cursor)=>['cursor'=>$cursor?->toArray(),'array'=>$page->toArray(),'queries'=>count($db->getQueryLog())];
    // Pinned Laravel does not propagate cursor constraints through deeper union arms.
    // Keep native nested read/count coverage; .NET separately verifies progressing traversal.
    if($shape!=='nested'){
        for($step=0;$step<10;$step++){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);$cursor=$page->nextCursor();if($cursor===null)break;}
        if(($cursor=$page->previousCursor())!==null){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);}
    }
    $cases[]=['shape'=>$shape,'all'=>$all,'direction'=>$direction,'perPage'=>$size,'items'=>$items,'count'=>$count,'paginationCount'=>$paginationCount,'frames'=>$frames];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
