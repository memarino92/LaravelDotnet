<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['nested-joins'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);



// DatabaseQueryBuilderTest::testJoinsWithNestedJoins, testJoinsWithMultipleNestedJoins,
// testJoinsWithNestedJoinWithAdvancedSubqueryCondition.
class NestedJoinUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (1),(2),(3),(4)');$db->statement('create table profiles (id integer primary key,user_id integer,type_id integer,country_id integer,enabled integer)');$db->statement('insert into profiles values (1,1,1,1,1),(2,2,2,2,1),(3,3,3,3,0),(4,4,4,9,1)');$db->statement('create table types (id integer primary key,category_id integer)');$db->statement('insert into types values (1,1),(2,2),(3,2),(4,3)');$db->statement('create table countries (id integer primary key,planet_id integer)');$db->statement('insert into countries values (1,1),(2,2),(3,3)');$db->statement('create table planets (id integer primary key,settled integer,population integer)');$db->statement('insert into planets values (1,1,10000),(2,0,20000),(3,1,30000)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['inner','left'] as $outer)foreach(['inner','left','right','cross'] as $inner)foreach(['simple','multiple','advanced'] as $shape)foreach(['before','after'] as $bindingOrder)foreach(['table','subquery'] as $sourceKind){
    $query=$kind==='raw'?$db->table('users'):NestedJoinUser::query();
    $configure=function($join)use($inner,$shape,$bindingOrder){
        $join->on('users.id','=','profiles.user_id');if($bindingOrder==='before')$join->where('profiles.enabled',1);
        if($shape==='simple')$join->join('types','profiles.type_id','=','types.id',type:$inner);
        else{
            $join->join('types',fn($child)=>$child->on('profiles.type_id','=','types.id')->where('types.category_id','>=',2),type:$inner);
            $join->leftJoin('countries',function($country){$country->on('profiles.country_id','=','countries.id')->join('planets',fn($planet)=>$planet->on('countries.planet_id','=','planets.id')->where('planets.settled',1)->where('planets.population','>=',10000));});
        }
        if($bindingOrder==='after')$join->where('profiles.enabled',1);
        if($shape==='advanced')$join->whereExists(fn($q)=>$q->from('countries')->selectRaw('1')->join('planets',fn($p)=>$p->on('countries.planet_id','=','planets.id')->where('planets.settled',1))->whereColumn('countries.id','profiles.country_id')->where('planets.population','>=',10000));
    };
    if($sourceKind==='subquery')$query->joinSub($db->table('profiles')->where('profiles.id','>',0),'profiles',$configure,type:$outer);else $query->join('profiles',$configure,type:$outer);
    $query->select('users.id as user_id','profiles.id as profile_id','types.id as type_id');
    if($shape!=='simple')$query->addSelect('countries.id as country_id','planets.id as planet_id');
    $query->where('users.id','>',0);$ordered=clone $query;$ordered->orderBy('user_id')->orderBy('profile_id')->orderBy('type_id');if($shape!=='simple')$ordered->orderBy('country_id')->orderBy('planet_id');
    $cases[]=['kind'=>$kind,'outer'=>$outer,'inner'=>$inner,'shape'=>$shape,'bindingOrder'=>$bindingOrder,'source'=>$sourceKind,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'rows'=>$ordered->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
