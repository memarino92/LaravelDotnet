<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['subquery-projections'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original projection tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned projection runtime changed: '.$path);
// Integration testSelectWithSubQuery/testAddSelectWithSubQuery; unit testSubSelect/testSubSelectResetBindings/testSelectExpression.
class ProjectionPost extends Illuminate\Database\Eloquent\Model {protected $table='posts';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table posts (id integer primary key, title text, content text)');$db->table('posts')->insert([['id'=>1,'title'=>'Foo Post','content'=>'Lorem Ipsum.'],['id'=>2,'title'=>'Bar Post','content'=>'Different content.']]);
$cases=[];
foreach(['raw','model'] as $kind)foreach(['builder','callback','model'] as $sourceKind)foreach(['correlated','bound','union','tableless'] as $shape)foreach(['only','append','replace'] as $projection)foreach([0,1,2] as $minimum){
    if($sourceKind==='model'&&$shape==='tableless')continue;
    $query=$kind==='raw'?$db->table('posts'):ProjectionPost::query();$query->where('posts.id','>',$minimum);
    if($projection==='append')$query->select('id')->addSelect('title');
    $configure=static function($source) use($shape,$db){
        if($shape==='tableless'){$source->select('content');return;}
        $source->from('posts','source');
        if($shape==='bound')$source->selectRaw('? || content',['prefix / 日本 '])->where('source.id',1);
        else {$source->select('content')->whereColumn('source.id','posts.id');if($shape==='union')$source->unionAll($db->query()->selectRaw('?', ['fallback']))->limit(1);}
    };
    if($sourceKind==='callback')$source=$configure;else{$source=$sourceKind==='model'?ProjectionPost::query():$db->query();$configure($source);}
    $query->selectSub($source,'foo')->selectExpression('1 + 1','expr')->selectExpression($db->raw('2 + 2'),'expr2');
    if($projection==='replace')$query->select('id','title');
    $query->orderBy('posts.id');
    $items=$query->get()->map(static fn($item)=>$item instanceof Illuminate\Database\Eloquent\Model?$item->getAttributes():(array)$item)->all();
    $cases[]=['kind'=>$kind,'sourceKind'=>$sourceKind,'shape'=>$shape,'projection'=>$projection,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'items'=>$items];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
