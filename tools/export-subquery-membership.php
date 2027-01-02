<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['subquery-membership'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original membership subquery tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned membership runtime changed: '.$path);
// DatabaseQueryBuilderTest::testSubSelectWhereIns, expanded with empty, union, null and correlated sources.
class MembershipUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key, age integer)');$db->table('users')->insert([['id'=>1,'age'=>20],['id'=>2,'age'=>26],['id'=>3,'age'=>30],['id'=>4,'age'=>40],['id'=>5,'age'=>50]]);
$cases=[];
foreach(['raw','model'] as $kind)foreach(['builder','callback','model'] as $sourceKind)foreach(['limited','empty','null','union','correlated'] as $shape)foreach(['whereIn','whereNotIn','orWhereIn','orWhereNotIn'] as $method)foreach([0,25,35] as $age){
    $query=$kind==='raw'?$db->table('users'):MembershipUser::query();$query->where('users.id',str_starts_with($method,'or')?-1:2);
    $configure=static function($q) use($shape,$age,$db){
        $q->from('users','source')->select('source.id')->where('source.age','>',$age);
        if($shape==='limited')$q->orderBy('source.id')->limit(3);
        elseif($shape==='empty')$q->where('source.id',-1);
        elseif($shape==='null')$q->select($db->raw('null'));
        elseif($shape==='union')$q->unionAll($db->query()->selectRaw('?', [1]));
        elseif($shape==='correlated')$q->whereColumn('source.id','users.id');
    };
    if($sourceKind==='callback')$query->$method('users.id',$configure);
    else {$source=$sourceKind==='model'?MembershipUser::query():$db->query();$configure($source);$query->$method('users.id',$source);}
    $cases[]=['kind'=>$kind,'sourceKind'=>$sourceKind,'shape'=>$shape,'method'=>$method,'age'=>$age,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('users.id')->pluck('users.id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
