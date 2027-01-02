<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['nested-derived-joins'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);



// DatabaseQueryBuilderTest::testJoinSub, testJoinsWithNestedJoins and testJoinsWithMultipleNestedJoins.
class DerivedJoinUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class DerivedJoinType extends Illuminate\Database\Eloquent\Model {protected $table='types';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (1),(2),(3),(4)');$db->statement('create table profiles (id integer primary key,user_id integer,type_id integer,enabled integer)');$db->statement('insert into profiles values (1,1,1,1),(2,2,2,1),(3,3,3,0),(4,4,4,1)');$db->statement('create table types (id integer primary key,category_id integer,country_id integer)');$db->statement('insert into types values (1,1,1),(2,2,2),(3,2,3),(4,3,9)');$db->statement('create table countries (id integer primary key,planet_id integer)');$db->statement('insert into countries values (1,1),(2,2),(3,3)');$db->statement('create table planets (id integer primary key,settled integer)');$db->statement('insert into planets values (1,1),(2,0),(3,1)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['inner','left'] as $outer)foreach(['inner','left','right','cross'] as $inner)foreach([false,true] as $grandchild)foreach(['before','after'] as $bindingOrder)foreach(['raw','callback','model','derived','union'] as $sourceKind){
    if($inner==='cross'&&$grandchild)continue;
    $query=$kind==='raw'?$db->table('users'):DerivedJoinUser::query();
    $build=fn($q)=>$q->from('types')->select('id','category_id','country_id')->where('category_id','>=',2);$raw=$db->query();$build($raw);
    $model=DerivedJoinType::query()->select('id','category_id','country_id')->where('category_id','>=',2);
    $derived=$db->query()->fromSub($db->table('types')->where('category_id','>=',2),'eligible')->select('eligible.id','eligible.category_id','eligible.country_id')->where('eligible.id','<=',4);
    $union=$db->table('types')->select('id','category_id','country_id')->where('id',2)->unionAll($db->table('types')->select('id','category_id','country_id')->where('id',3));
    $source=match($sourceKind){'raw'=>$raw,'callback'=>$build,'model'=>$model,'derived'=>$derived,'union'=>$union};
    $query->join('profiles',function($parent)use($inner,$source,$grandchild,$bindingOrder){
        $parent->on('users.id','=','profiles.user_id');if($bindingOrder==='before')$parent->where('profiles.enabled',1);
        if($inner==='cross')$parent->crossJoinSub($source,'types');else $parent->joinSub($source,'types',function($child)use($grandchild){
            $child->on('profiles.type_id','=','types.id')->where('types.id','>',0);
            if($grandchild)$child->leftJoin('countries',fn($country)=>$country->on('types.country_id','=','countries.id')->join('planets',fn($planet)=>$planet->on('countries.planet_id','=','planets.id')->where('planets.settled',1)));
        },type:$inner);
        if($bindingOrder==='after')$parent->where('profiles.enabled',1);
    },type:$outer)->select('users.id as user_id','profiles.id as profile_id','types.id as type_id');
    if($grandchild)$query->addSelect('countries.id as country_id','planets.id as planet_id');$query->where('users.id','>',0);
    $ordered=clone $query;$ordered->orderBy('user_id')->orderBy('profile_id')->orderBy('type_id');if($grandchild)$ordered->orderBy('country_id')->orderBy('planet_id');
    $cases[]=['kind'=>$kind,'outer'=>$outer,'inner'=>$inner,'grandchild'=>$grandchild,'bindingOrder'=>$bindingOrder,'source'=>$sourceKind,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'rows'=>$ordered->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
$orders=[];
foreach(['root','nested'] as $shape){$order=[];$source=$db->table('types')->select('id')->beforeQuery(function($q)use(&$order){$order[]='source';$q->where('category_id','>=',2);});$configure=function($join)use(&$order){$order[]='conditions';$join->on('profiles.type_id','=','picked.id');};if($shape==='root')$db->table('profiles')->joinSub($source,'picked',$configure);else $db->table('users')->join('profiles',fn($parent)=>$parent->on('users.id','=','profiles.user_id')->joinSub($source,'picked',$configure));$orders[$shape]=$order;}
file_put_contents($argv[2],json_encode(['cases'=>$cases,'callbackOrder'=>$orders],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
