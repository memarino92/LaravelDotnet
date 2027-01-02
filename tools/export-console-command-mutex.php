<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-command-mutex'];
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned mutex runtime changed: '.$file);
if(hash_file('sha256',$argv[1].'/CacheCommandMutexTest.php')!==$spec['files']['tests/Console/CacheCommandMutexTest.php']) throw new RuntimeException('Original mutex tests changed.');
class MutexCommand extends Illuminate\Console\Command {protected $name='command-name';}
class IdentifiedMutexCommand extends MutexCommand {public function __construct(public $identifier) {parent::__construct();} public function isolatableId() {return $this->identifier;}}
class ExpiringMutexCommand extends IdentifiedMutexCommand {public function __construct($identifier,public $expiration) {parent::__construct($identifier);} public function isolationLockExpiresAt() {return $this->expiration;}}
class AddOnlyStore implements Illuminate\Contracts\Cache\Store {
    public function __construct(private $store) {} public function get($key) {return $this->store->get($key);} public function many(array $keys) {return $this->store->many($keys);}
    public function put($key,$value,$seconds) {return $this->store->put($key,$value,$seconds);} public function putMany(array $values,$seconds) {return $this->store->putMany($values,$seconds);}
    public function touch($key,$seconds) {return $this->store->touch($key,$seconds);} public function increment($key,$value=1) {return $this->store->increment($key,$value);} public function decrement($key,$value=1) {return $this->store->decrement($key,$value);}
    public function forever($key,$value) {return $this->store->forever($key,$value);} public function forget($key) {return $this->store->forget($key);} public function flush() {return $this->store->flush();} public function getPrefix() {return $this->store->getPrefix();}
}
$cases=[]; $executions=[];
try {
foreach([false,true] as $locking) foreach([null,'custom'] as $selected) foreach(['absent',null,'',0,'日本'] as $id) foreach(['default',null,0,-2,2,3600,'2.9tail','duration','fraction','deadline','past'] as $expiration) {
    if($id==='absent' && $expiration!=='default') continue;
    Carbon\Carbon::setTestNow('2026-01-01 00:00:00.250000 UTC');
    $store=new Illuminate\Cache\ArrayStore; $repository=new Illuminate\Cache\Repository($locking?$store:new AddOnlyStore($store));
    $factory=new class($repository) implements Illuminate\Contracts\Cache\Factory {public array $names=[]; public function __construct(private $repository) {} public function store($name=null) {$this->names[]=$name; return $this->repository;}};
    $mutex=new Illuminate\Console\CacheCommandMutex($factory); $mutex->useStore($selected);
    $expiry=match($expiration) {'duration'=>Carbon\CarbonInterval::seconds(2),'fraction'=>Carbon\CarbonInterval::milliseconds(500),'deadline'=>Carbon\Carbon::now()->addSeconds(2),'past'=>Carbon\Carbon::now()->subSecond(),default=>$expiration};
    $command=$id==='absent'?new MutexCommand():($expiration==='default'?new IdentifiedMutexCommand($id):new ExpiringMutexCommand($id,$expiry));
    $frames=[];
    foreach(['create','create','exists','forget','forget','exists','create','forget','create','advance','create','exists','forget'] as $action) {
        $result=match($action) {'create'=>$mutex->create($command),'exists'=>$mutex->exists($command),'forget'=>$mutex->forget($command),'advance'=>Carbon\Carbon::setTestNow(Carbon\Carbon::now()->addSeconds(3))};
        $frames[]=['action'=>$action,'result'=>$action==='advance'?null:$result];
    }
    $cases[]=compact('locking','selected','id','expiration','frames')+['separator'=>DIRECTORY_SEPARATOR,'resolved'=>$factory->names];
}
foreach([false,true,null,3] as $default) foreach([false,true] as $allowed) foreach(['absent',false,true,null,0,5,2.9,'7',' 2.5 ','1e2','abc','2tail',''] as $value) foreach([false,true] as $throws) {
    $mutex=new class($allowed) implements Illuminate\Console\CommandMutex {
        public array $calls=[]; public function __construct(private bool $allowed) {} public function create($command) {$this->calls[]='create'; return $this->allowed;} public function exists($command) {return !$this->allowed;} public function forget($command) {$this->calls[]='forget'; return true;}
    };
    $command=new class($default,$throws) extends Illuminate\Console\Command implements Illuminate\Contracts\Console\Isolatable {
        protected $name='isolated'; protected $isolatedExitCode=11; public int $ran=0;
        public function __construct($default,private bool $throws) {$this->isolated=$default; parent::__construct();}
        public function handle() {$this->ran++; if($this->throws) throw new RuntimeException('handler failed'); $this->line('ran'); return 7;}
    };
    $container=new Illuminate\Foundation\Application; $container->instance(Illuminate\Console\CommandMutex::class,$mutex); $command->setLaravel($container);
    $input=new Symfony\Component\Console\Input\ArrayInput($value==='absent'?[]:['--isolated'=>$value]); $input->setInteractive(false); $output=new Symfony\Component\Console\Output\BufferedOutput;
    $exit=null; $error=null; try {$exit=$command->run($input,$output);} catch(Throwable $failure) {$error=$failure->getMessage();}
    $option=$command->getDefinition()->getOption('isolated');
    $executions[]=compact('default','allowed','value','throws','exit','error')+['ran'=>$command->ran,'calls'=>$mutex->calls,'output'=>$output->fetch(),'newline'=>PHP_EOL,'definition'=>['default'=>$option->getDefault(),'description'=>$option->getDescription(),'optional'=>$option->isValueOptional()]];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases,'executions'=>$executions],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
} finally {Carbon\Carbon::setTestNow();}
