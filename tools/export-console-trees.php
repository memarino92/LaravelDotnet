<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-application'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned console source changed: '.$file);
if (hash_file('sha256',$argv[1].'/Application.php')!==hash_file('sha256',__DIR__.'/reference-framework/vendor/laravel/framework/src/Illuminate/Console/Application.php')) throw new \RuntimeException('Downloaded application differs from the runtime.');
$_SERVER['PHP_SELF']='tree-app'; $_SERVER['argv'][0]='tree-app'; $_SERVER['SHELL']='';
$_ENV['SHELL_VERBOSITY']=$_SERVER['SHELL_VERBOSITY']='0'; putenv('SHELL_VERBOSITY=0');
class TreeTrace { public $calls=[]; public $outerChain; public $sameChain=true; }
class TreeProbeCommand extends \Symfony\Component\Console\Command\Command {
    public function __construct(private TreeTrace $trace,private array $spec) {
        parent::__construct($spec['name']); $this->setDescription('Command '.$spec['name'])->setAliases($spec['aliases'])->setHidden($spec['hidden']);
        $definition=[];
        foreach ($spec['arguments'] as $argument) $definition[]=new \Symfony\Component\Console\Input\InputArgument($argument,2);
        foreach ($spec['options'] as $option) $definition[]=new \Symfony\Component\Console\Input\InputOption($option['name'],$option['shortcut'],$option['mode'],'',$option['default']);
        $this->setDefinition($definition);
    }
    protected function execute(\Symfony\Component\Console\Input\InputInterface $input,\Symfony\Component\Console\Output\OutputInterface $output): int {
        $chain=$this->getApplication()->getCommandChain(); $queries=[];
        foreach (['tree','t','tree:branch','tree:leaf','tree:implicit','outside','tree:alias','missing'] as $query) $queries[$query]=$chain?->getCommand($query)?->getName();
        $this->trace->calls[]=['command'=>$this->getName(),'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),
            'chain'=>$chain ? ['commands'=>array_map(fn($command)=>$command->getName(),$chain->getCommands()),'inputs'=>array_map(fn($value)=>['arguments'=>$value->getArguments(),'options'=>$value->getOptions()],$chain->getInputs()),'queries'=>$queries,'classCommand'=>$chain->getCommand(self::class)?->getName(),'classInputSame'=>$chain->getInput(self::class)===$input] : null];
        $output->writeln('ran:'.$this->getName()); return $this->spec['status'];
    }
}
function option($name,$shortcut=null,$mode=1,$default=null) { return compact('name','shortcut','mode','default'); }
function node($name,$status,$arguments=[],$options=[],$aliases=[],$hidden=false) { return compact('name','status','arguments','options','aliases','hidden'); }
$registries=[]; $cases=[];
foreach ([false,true] as $ownArguments) {
    $id=$ownArguments ? 'arguments' : 'plain';
    $definitions=[
        node('tree',10,$ownArguments ? ['rootArg'] : [],[option('root','r',4,'R'),option('shared',null,4,'root')],['t','tree:self']),
        node('tree:leaf',11,['value'],[option('leaf','l'),option('shared',null,4,'leaf')],['tree:kid']),
        node('tree:branch',12,[],[option('branch','b',4,'B')]),
        node('tree:branch:leaf',13,['value'],[option('leaf','l'),option('tags',null,2|8,[])]),
        node('tree:implicit:leaf',14,['value']),
        node('outside',15,[],[option('outside')],['tree:alias']),
        node('tree:alias:orphan',16,['value']),
        node('tree:hidden',17,['value'],[],[],true),
    ];
    $registries[$id]=$definitions;
    $requests=[];
    foreach ([
        'tree','tree leaf','t leaf value','tree kid value','tree leaf --leaf --shared=chosen value',
        'tree --root=chosen leaf value','tree --shared=parent leaf --shared=child value',
        'tree branch leaf value','tree --root=chosen branch --branch=chosen leaf --tags=one --tags=two value',
        'tree --env=testing branch --env=production leaf value','tree --no-ansi branch leaf value','tree -vv branch leaf value',
        'tree implicit','tree implicit leaf value','tree alias','tree alias orphan value','tree hidden value',
        'tree self','tree missing','tree lefa','tree branch missing','tree -- leaf','tree --root leaf value',
        'tree leaf --unknown','tree --unknown leaf','tree leaf --help','tree leaf --help --format=json',
        'tree --help --format=json leaf','tree branch leaf --version','tree --quiet branch leaf value',
        'tree:leaf direct','tree:branch leaf value'
    ] as $line) $requests[]=['line',$line];
    foreach ([
        [0=>'leaf',1=>'value'],['--root'=>'chosen',0=>'branch','--branch'=>'chosen',1=>'leaf',2=>'value'],
        [0=>'branch',1=>'leaf','value'=>'named'],['rootArg'=>'leaf'],[0=>'--',1=>'leaf'],
        ['--env'=>'testing',0=>'leaf',1=>'value'],[0=>'alias',1=>'orphan',2=>'value'],[0=>'leaf','--help'=>true]
    ] as $values) $requests[]=['values',$values];
    foreach ($requests as [$kind,$request]) {
        $trace=new TreeTrace; $container=new \Illuminate\Foundation\Application; $container['env']='testing';
        $application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
        foreach ($definitions as $definition) $application->add(new TreeProbeCommand($trace,$definition));
        $status=null; $error=null;
        try { $status=$kind==='line' ? $application->call($request) : $application->call('tree',$request); }
        catch (\Throwable $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'alternatives'=>method_exists($failure,'getAlternatives') ? $failure->getAlternatives() : []]; }
        $cases[]=['registry'=>$id,'kind'=>$kind,'input'=>$request,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$application->output()),'calls'=>$trace->calls,'chainCleared'=>$application->getCommandChain()===null];
    }
}
class NestedTreeRoot extends \Illuminate\Console\Command { protected $signature='nested'; public function handle() { throw new \RuntimeException('Ancestor must not run.'); } }
class NestedTreeLeaf extends \Illuminate\Console\Command {
    protected $signature='nested:leaf';
    public function handle() {
        $trace=$this->laravel['tree-trace'];
        $trace->outerChain=$this->getApplication()->getCommandChain();
        $trace->calls[]=['stage'=>'before','commands'=>array_map(fn($command)=>$command->getName(),$this->getApplication()->getCommandChain()->getCommands())];
        $status=$this->call(NestedTreeChild::class);
        $trace->sameChain=$trace->sameChain && $trace->outerChain===$this->getApplication()->getCommandChain();
        $trace->calls[]=['stage'=>'after','commands'=>array_map(fn($command)=>$command->getName(),$this->getApplication()->getCommandChain()->getCommands())];
        return $status;
    }
}
class NestedTreeChild extends \Illuminate\Console\Command {
    protected $signature='nested-child';
    public function handle() {
        $trace=$this->laravel['tree-trace']; $trace->sameChain=$trace->sameChain && $trace->outerChain===$this->getApplication()->getCommandChain();
        $this->laravel['tree-trace']->calls[]=['stage'=>'child','commands'=>array_map(fn($command)=>$command->getName(),$this->getApplication()->getCommandChain()->getCommands())];
        return 7;
    }
}
$trace=new TreeTrace; $container=new \Illuminate\Foundation\Application; $container['env']='testing'; $container->instance('tree-trace',$trace);
$application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
$application->add(new NestedTreeRoot); $application->add(new NestedTreeLeaf);
$nested=['status'=>$application->call('nested leaf'),'calls'=>$trace->calls,'chainCleared'=>$application->getCommandChain()===null,'identityPreserved'=>$trace->sameChain];
file_put_contents($argv[2],json_encode(['reference'=>'Actual pinned Laravel Application::call / Symfony runtime command-tree resolution and CommandChain. Ancestors are inspected through the live chain; each case uses a fresh app/container.','registries'=>$registries,'cases'=>$cases,'nested'=>$nested],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
