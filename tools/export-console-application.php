<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-application'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned application source changed: '.$file);
require $argv[1].'/FakeCommandWithInputPrompting.php';
require $argv[1].'/FakeCommandWithArrayInputPrompting.php';
require $argv[1].'/ConsoleApplicationTest.php';
require_once __DIR__.'/native-test-inventory.php';
function definitionObservation($definition) {
    return ['arguments'=>array_values(array_map(fn($argument)=>['name'=>$argument->getName(),'required'=>$argument->isRequired(),'array'=>$argument->isArray(),'description'=>$argument->getDescription(),'default'=>$argument->getDefault()],$definition->getArguments())),
        'options'=>array_values(array_map(fn($option)=>['name'=>$option->getName(),'shortcut'=>$option->getShortcut(),'acceptValue'=>$option->acceptValue(),'valueRequired'=>$option->isValueRequired(),'valueOptional'=>$option->isValueOptional(),'array'=>$option->isArray(),'negatable'=>$option->isNegatable(),'description'=>$option->getDescription(),'default'=>$option->getDefault()],$definition->getOptions()))];
}
$cases=[]; $defaults=null;
foreach (['CommandWithNoAliasViaAttribute','CommandWithAliasViaAttribute','CommandWithNoAliasViaProperty','CommandWithAliasViaProperty'] as $source) {
    $container=new \Illuminate\Foundation\Application;
    $events=new \Illuminate\Events\Dispatcher($container); $started=[];
    $events->listen(\Illuminate\Console\Events\ArtisanStarting::class,function($event) use (&$started) { $started[]=$event->artisan; });
    $application=new \Illuminate\Console\Application($container,$events,'testing');
    if ($defaults===null) $defaults=['name'=>$application->getName(),'version'=>$application->getVersion(),'commands'=>array_keys($application->all()),'definition'=>definitionObservation($application->getDefinition())];
    $class='Illuminate\\Tests\\Console\\'.$source;
    $resolved=$application->resolve($class); $application->setContainerCommandLoader();
    $primary=$application->get('command-name'); $alias=null; $error=null;
    try { $alias=$application->get('command-alias'); }
    catch (\Symfony\Component\Console\Exception\CommandNotFoundException $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage()]; }
    $registered=[];
    foreach ($application->all() as $name=>$command) if ($command instanceof $class) $registered[]=$name;
    $cases[]=['source'=>$source,'resolveReturnedNull'=>$resolved===null,'startingCount'=>count($started),'startingApplicationSame'=>count($started)===1 && $started[0]===$application,'name'=>$primary->getName(),'aliases'=>$primary->getAliases(),'registeredNames'=>$registered,'aliasSame'=>$alias===null ? null : $alias===$primary,'aliasError'=>$error];
}
$methods=NativeTestInventory::fromSource(file_get_contents($argv[1].'/ConsoleApplicationTest.php'),'ConsoleApplicationTest');
$bindings=[];
foreach ([
    ['argv',['help']], ['argv',['help','--ansi']], ['argv',['help','--no-ansi']],
    ['argv',['help','--ansi','--no-ansi']], ['argv',['help','--no-ansi','--ansi']],
    ['argv',['help','--no-ansi=1']], ['argv',['help','--ansi=false']], ['argv',['help','-vvv']],
    ['argv',['help','--env=testing']], ['argv',['help','-nq']],
    ['values',['command'=>'help','--no-ansi'=>true]], ['values',['command'=>'help','--ansi'=>null]],
    ['values',['command'=>'help','--ansi'=>false]], ['values',['command'=>'help','--no-ansi'=>'kept']],
    ['values',['command'=>'help','--ansi'=>true,'--no-ansi'=>false]], ['values',['command'=>'help','-vvv'=>true]],
] as [$kind,$values]) {
    try {
        $input=$kind==='argv' ? new \Symfony\Component\Console\Input\ArgvInput(['artisan',...$values],$application->getDefinition()) : new \Symfony\Component\Console\Input\ArrayInput($values,$application->getDefinition());
        $bindings[]=['kind'=>$kind,'input'=>$values,'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),'positive'=>$input->getOption('ansi'),'negative'=>$input->getOption('no-ansi'),'hasNegative'=>$input->hasOption('no-ansi'),'error'=>null];
    } catch (\LogicException|\RuntimeException $error) { $bindings[]=['kind'=>$kind,'input'=>$values,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
$policies=[];
foreach ([
    [['name'=>'ansi','negatable'=>true]], [['name'=>'ansi','negatable'=>true,'default'=>true]], [['name'=>'ansi','negatable'=>true,'default'=>false]],
    [['name'=>'ansi','negatable'=>true,'default'=>'bad']], [['name'=>'ansi','negatable'=>true,'acceptsValue'=>true]], [['name'=>'ansi','negatable'=>true,'array'=>true]],
    [['name'=>'ansi','negatable'=>true],['name'=>'no-ansi']], [['name'=>'no-ansi'],['name'=>'ansi','negatable'=>true]],
    [['name'=>'ansi','negatable'=>true,'default'=>false],['name'=>'ansi']], [['name'=>'ansi','negatable'=>true],['name'=>'ansi','negatable'=>true]],
] as $values) {
    $phase='constructor';
    try {
        $options=array_map(fn($value)=>new \Symfony\Component\Console\Input\InputOption($value['name'],null,(!empty($value['acceptsValue']) ? 4 : 1)|(!empty($value['negatable']) ? 16 : 0)|(!empty($value['array']) ? 8 : 0),'',$value['default'] ?? null),$values);
        $phase='definition'; $definition=new \Symfony\Component\Console\Input\InputDefinition($options);
        $input=new \Symfony\Component\Console\Input\ArgvInput(['artisan'],$definition);
        $policies[]=['definitions'=>$values,'options'=>$input->getOptions(),'error'=>null];
    } catch (\LogicException|\RuntimeException $error) { $policies[]=['definitions'=>$values,'error'=>['phase'=>$phase,'type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
$lines=['','help --raw --format=txt --no-interaction --env=testing','demo "a b" \'c d\'','demo --value="a b"','demo a\\ b','demo "" \'\'','demo unmatched"quote','demo "unterminated','demo trailing\\','\\','demo "\\n\\t\\r\\v\\b\\f\\a\\e"','demo "\\101\\777\\400\\x41\\x0\\xGG\\8"','demo prefix"\\x""41"','demo "\\x""41"',"demo \"a\\\nb\"",'demo 日本語 "😀 café"'];
foreach (range(0,255) as $byte) { $lines[]='demo a'.chr($byte).'b'; $lines[]='demo "a'.chr($byte).'b"'; $lines[]="demo 'a".chr($byte)."b'"; }
$tokenization=[];
foreach ($lines as $line) {
    $input=new \Symfony\Component\Console\Input\StringInput($line);
    $tokenization[]=['input'=>base64_encode($line),'tokens'=>array_map(base64_encode(...),$input->getRawTokens())];
}
$prompts=[];
foreach ([['scalar',[]],['scalar',['name'=>'foo']],['scalar',['name'=>null]],['array',[]],['array',['names'=>['foo','bar','baz']]],['array',['names'=>[]]],['scalar',['--no-interaction'=>true]],['array',['--no-interaction'=>true]]] as [$kind,$parameters]) {
    $container=new \Illuminate\Foundation\Application(__DIR__); $container['env']='testing';
    $application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
    $command=$kind==='scalar' ? new \Illuminate\Tests\Console\Fixtures\FakeCommandWithInputPrompting : new \Illuminate\Tests\Console\Fixtures\FakeCommandWithArrayInputPrompting;
    $application->add($command); $status=null; $error=null;
    try { $status=$application->call($command->getName(),$parameters); }
    catch (\RuntimeException $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage()]; }
    $key=$kind==='scalar' ? 'name' : 'names';
    $prompts[]=['kind'=>$kind,'input'=>$parameters,'prompted'=>$command->prompted,'value'=>$command->argument($key),'options'=>$command->options(),'status'=>$status,'error'=>$error];
}
$_SERVER['PHP_SELF']='artisan'; $_SERVER['SHELL']=''; $_SERVER['argv'][0]='artisan';
$container=new \Illuminate\Foundation\Application; $container['env']='testing';
$application=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
$help=[];
foreach ([false,true] as $raw) {
    $parameters=['--format'=>'txt','--no-interaction'=>true,'--env'=>'testing']; if ($raw) $parameters['--raw']=true;
    $status=$application->call('help',$parameters);
    $text=str_replace("\r\n","\n",$application->output());
    $empty=$application->output();
    $line=$application->call('help --format=txt --no-interaction --env=testing'.($raw ? ' --raw' : ''));
    $help[]=['raw'=>$raw,'status'=>$status,'output'=>$text,'secondFetch'=>$empty,'lineStatus'=>$line,'lineOutput'=>str_replace("\r\n","\n",$application->output())];
}
$descriptorHelp=[];
$sample=new class extends \Illuminate\Console\Command {
    public $seenInput;
    public function handle() { $this->seenInput=$this->arguments(); return 0; }
    protected $name='sample:describe';
    protected $description="Unicode café / 日本語 😀\nsecond line";
    protected $aliases=['sample:alias'];
    protected $help='Run %command.invocation% with <info>care</info>.';
    protected function getArguments() { return [
        ['name', \Symfony\Component\Console\Input\InputArgument::OPTIONAL, "A name\nwith whitespace", 'café/path',['alice','bob']],
        ['tags', \Symfony\Component\Console\Input\InputArgument::OPTIONAL | \Symfony\Component\Console\Input\InputArgument::IS_ARRAY, 'Tags', ['one', '日本語'],['red','blue']],
    ]; }
    protected function getOptions() { return [
        ['path','p',\Symfony\Component\Console\Input\InputOption::VALUE_REQUIRED,"A path café / 日本語 ©\nsecond line",'C:\\temp/path',function($input,$suggestions) { $suggestions->suggestPaths()->suggestDirectories()->suggestValue(new \Symfony\Component\Console\Completion\Suggestion('custom/path','A custom path')); return []; }],
        ['mode',null,\Symfony\Component\Console\Input\InputOption::VALUE_OPTIONAL,'Mode','fast',['fast','safe']],
        ['feature',null,\Symfony\Component\Console\Input\InputOption::VALUE_NEGATABLE,'Feature',true],
    ]; }
};
$application->add($sample);
foreach (['json','md','xml','rst'] as $format) foreach (['help','list','completion','sample:describe'] as $target) foreach ([false,true] as $hidden) {
    $parameters=['command_name'=>$target,'--format'=>$format];
    if ($hidden) $parameters['--show-hidden-options']=true;
    $status=$application->call('help',$parameters);
    $descriptorHelp[]=['format'=>$format,'command'=>$target,'hidden'=>$hidden,'status'=>$status,'output'=>$application->output()];
}
foreach ([['sample:describe:child','Child',false,[]],['sample:tree','Tree',false,['other:tree']],['sample:tree:leaf','Leaf',false,[]],['sample:hidden','Hidden',true,[]],['秘密:表示','Unicode name',false,[]]] as [$name,$description,$hidden,$aliases]) {
    $application->add((new \Symfony\Component\Console\Command\Command($name))->setDescription($description)->setHidden($hidden)->setAliases($aliases));
}
$listExecutions=[];
foreach ([['txt',null,false,false],['txt',null,true,false],['txt','sample',false,false],['txt','sam',false,false],['txt','sample',true,false],['json','sample',false,false],['json','sample',false,true],['xml','sample',false,false],['xml','sample',false,true],['md','sample',false,false],['md','sample',false,true],['txt','sample:tr',false,false],['txt','秘密',true,false],['txt','missingzz',false,false],['txt','semple',false,false],['rst','sample',false,false],['rst','sample',false,true],['rst',null,false,false],['rst','sample:tr',false,false]] as [$format,$namespace,$raw,$short]) {
    $parameters=['--format'=>$format]; if ($namespace!==null) $parameters['namespace']=$namespace;
    if ($raw) $parameters['--raw']=true; if ($short) $parameters['--short']=true;
    $status=null; $error=null;
    try { $status=$application->call('list',$parameters); }
    catch (\Symfony\Component\Console\Exception\NamespaceNotFoundException $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'alternatives'=>$failure->getAlternatives()]; }
    $listExecutions[]=['format'=>$format,'namespace'=>$namespace,'raw'=>$raw,'short'=>$short,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$application->output())];
}
$completionScripts=[];
foreach (['bash','fish','zsh','unsupported','',null] as $shell) {
    $parameters=$shell===null ? [] : ['shell'=>$shell];
    $status=$application->call('completion',$parameters);
    $completionScripts[]=['shell'=>$shell,'status'=>$status,'output'=>$application->output()];
}
$completionWarnings=[];
set_error_handler(function($severity,$message,$file,$line) use (&$completionWarnings) {
    if ($severity===E_WARNING && $message==='Uninitialized string offset 0' && basename($file)==='CompletionInput.php' && $line===105) { $completionWarnings[]=$message; return true; }
    return false;
});
$completionDefinition=new \Symfony\Component\Console\Input\InputDefinition([
    new \Symfony\Component\Console\Input\InputArgument('command',1),
    new \Symfony\Component\Console\Input\InputArgument('name',2,'','default'),
    new \Symfony\Component\Console\Input\InputArgument('rest',2|4),
    new \Symfony\Component\Console\Input\InputOption('required','r',2),
    new \Symfony\Component\Console\Input\InputOption('optional','o',4),
    new \Symfony\Component\Console\Input\InputOption('flag','f',1),
    new \Symfony\Component\Console\Input\InputOption('feature',null,16),
    new \Symfony\Component\Console\Input\InputOption('secret','s',2|64),
]);
$completionInputs=[];
$seeds=[[],['demo'],['demo','name'],['demo','name','one','two'],['--required','value','demo'],['--unknown','demo'],['demo','--required','a','name'],['demo','-fr','a'],['demo','--','--required','name'],['demo','--required','--flag','name'],['demo','--flag=bad','name']];
foreach (['','-','--','--req','--required','--required=','--required=0','--required=value','-r','-rvalue','-fr','-frvalue','-ff','--optional','--optional=','--flag','--no-feature','--secret','-s','--feature','--unknown','--','日本語'] as $token) { $seeds[]=['demo',$token]; $seeds[]=['demo',$token,'future']; }
foreach ($seeds as $tail) {
    $tokens=['artisan',...$tail];
    foreach (range(1,count($tokens)) as $current) {
        $warningStart=count($completionWarnings);
        $input=\Symfony\Component\Console\Completion\CompletionInput::fromTokens($tokens,$current); $input->bind($completionDefinition);
        $completionInputs[]=['tokens'=>$tokens,'current'=>$current,'type'=>$input->getCompletionType(),'name'=>$input->getCompletionName(),'value'=>$input->getCompletionValue(),'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),'first'=>$input->getFirstArgument(),'display'=>(string)$input,'nativeWarnings'=>array_slice($completionWarnings,$warningStart)];
    }
}
$completionRequests=[];
$completionWords=[['artisan'],['artisan',''],['artisan','sa'],['artisan','sample:des'],['artisan','SAMPLE:DES'],['artisan','sample:alias'],['artisan','--ve'],['artisan','--env','testing','sam'],['artisan','sample:describe'],['artisan','sample:describe',''],['artisan','sample:describe','one',''],['artisan','sample:describe','--'],['artisan','sample:describe','--pa'],['artisan','sample:describe','--mode'],['artisan','sample:describe','--mode=fa'],['artisan','sample:describe','--mode','fa'],['artisan','sample:describe','-p'],['artisan','sample:describe','-pdir'],['artisan','sample:describe','--path','dir'],['artisan','sample:describe','--feature'],['artisan','sample:describe','--no-feature'],['artisan','sample:describe','--bad'],['artisan','sample:describe','--','--pa'],['artisan','help',''],['artisan','help','--format='],['artisan','list',''],['artisan','completion',''],['artisan','sample'],['artisan','sample','tr'],['artisan','sample','tree'],['artisan','sample','tree','leaf','--'],['artisan','other:tree',''],['artisan','sample','tree','leaf','ignored'],['artisan','sample:describe','child','--'],['artisan','sample:describe','child',''],['artisan','sample','--env=testing','tree','leaf','--'],['artisan','sample','--env','testing','tree','leaf','--'],['artisan','help','--']];
foreach (['bash','fish','zsh'] as $shell) foreach ($completionWords as $words) foreach (array_unique([count($words),max(1,count($words)-1)]) as $current) {
    $completionRequests[]=['--shell'=>$shell,'--input'=>$words,'--current'=>(string)$current,'--api-version'=>'2'];
}
foreach ([null,'','0','0.5','-1','abc','1','1.0-dev','1.0','1pl1','2','2.0-beta','2.1'] as $version) {
    $parameters=['--shell'=>'bash','--input'=>['artisan','sample:describe','--path=dir'],'--current'=>'2'];
    if ($version!==null) $parameters['--api-version']=$version;
    $completionRequests[]=$parameters;
}
foreach (['0','-1','bad',null,'10'] as $current) $completionRequests[]=['--shell'=>'bash','--input'=>['artisan'],'--current'=>$current];
$completionRequests[]=['--shell'=>'unsupported','--current'=>'1']; $completionRequests[]=[];
$completionRequests[]=['--shell'=>'bash','--input'=>['artisan','sample:describe','--path=dir'],'--current'=>'2','--api-version'=>'0.5','--symfony'=>'yes'];
$completionExecutions=[];
foreach ($completionRequests as $parameters) {
    $warningStart=count($completionWarnings); $status=null; $error=null;
    try { $status=$application->call('_complete',$parameters); }
    catch (\Symfony\Component\Console\Exception\ExceptionInterface $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage()]; }
    $completionExecutions[]=['input'=>$parameters,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$application->output()),'nativeWarnings'=>array_slice($completionWarnings,$warningStart)];
}
$asciiInputs=['ASCII only',"café / 日本語 😀",'Привет мир','αβγ Ελληνικά','中文 日本語 한국어','© ® ½ ¼ ¾ → ← ↔','𝕏 № ㎧ ㏞ ㏟',"e\u{0301} a\u{0308} A\u{030A}","x\0y\t\n",'İ ı ß Æ œ Ł ł Œ','emoji 🧑‍💻 🇺🇸 ☃️'];
foreach ((new \ReflectionClass(\Symfony\Component\String\AbstractUnicodeString::class))->getConstant('TRANSLIT') as $key=>$unused) $asciiInputs[]='x'.$key.'/end';
foreach (range(0x370,0x52f) as $code) $asciiInputs[]=mb_chr($code,'UTF-8');
for ($code=128;$code<=0x10ffff;$code+=4093) if ($code<0xd800 || $code>0xdfff) $asciiInputs[]=mb_chr($code,'UTF-8');
$asciiObservations=array_map(fn($input)=>['input'=>$input,'output'=>(new \Symfony\Component\String\UnicodeString($input))->ascii()->toString()],$asciiInputs);
function auditApplication($sample) {
    $container=new \Illuminate\Foundation\Application; $container['env']='testing';
    $app=new \Illuminate\Console\Application($container,new \Illuminate\Events\Dispatcher($container),'testing');
    $app->add(clone $sample);
    foreach ([['sample:describe:child','Child',false,[]],['sample:tree','Tree',false,['other:tree']],['sample:tree:leaf','Leaf',false,[]],['sample:hidden','Hidden',true,[]],['秘密:表示','Unicode name',false,[]]] as [$name,$description,$hidden,$aliases])
        $app->add((new \Symfony\Component\Console\Command\Command($name))->setDescription($description)->setHidden($hidden)->setAliases($aliases));
    return $app;
}
$helpAudit=[];
$requests=[
 ['line','help sample'], ['line','help sample tree'], ['line','help --format=json sample tree leaf'],
 ['line','help other:tree leaf'], ['line','help sample:des'], ['line','help sample:tree:l'], ['line','help SAMPLE:TREE:LE'],
 ['line','help --unknown sample'], ['line','help sample --unknown tree'], ['line','help sample tree --format=json'],
 ['line','help sample -- tree leaf'], ['line','help sample:nope'], ['line','help missing:command'], ['line','help semple'], ['line','help sa'],
 ['line','help sample:hidden'], ['line','help sample:tree --format=bad'], ['line','help sample:alias'], ['line','help --format=txt sample:describe'],
 ['values',['--format'=>'json','command_name'=>'sample',0=>'tree',1=>'leaf']],
 ['values',['command_name'=>'sample',0=>'tree',1=>'leaf','--format'=>'json']],
 ['values',['command_name'=>'sample','node'=>'tree']], ['values',[0=>'sample',1=>'--',2=>'tree']],
 ['values',['command_name'=>'sample','--unknown'=>true,0=>'tree']], ['values',['command_name'=>'sample','--format'=>null]],
 ['values',['--format'=>'json','command_name'=>'sample',0=>'tree','--ansi'=>false,1=>'leaf']],
];
foreach ($requests as [$kind,$input]) {
    $auditApplication=auditApplication($sample);
    $status=null; $error=null;
    try { $status=$kind==='line' ? $auditApplication->call($input) : $auditApplication->call('help',$input); }
    catch (\Symfony\Component\Console\Exception\ExceptionInterface $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'alternatives'=>method_exists($failure,'getAlternatives') ? $failure->getAlternatives() : []]; }
    $helpAudit[]=['kind'=>$kind,'input'=>$input,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$auditApplication->output())];
}
$helpFailureSequence=[]; $auditApplication=auditApplication($sample);
foreach (['help sample:tree --format=bad','help sample:alias','help sample:alias'] as $line) {
    $status=null; $error=null;
    try { $status=$auditApplication->call($line); }
    catch (\Symfony\Component\Console\Exception\ExceptionInterface $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'alternatives'=>[]]; }
    $helpFailureSequence[]=['input'=>$line,'status'=>$status,'error'=>$error,'output'=>str_replace("\r\n","\n",$auditApplication->output())];
}
$findAudit=[];
foreach (['sample:tree:l','SAMPLE:TREE:LE','sample:hidden','sample:alias','other:tr','sample:des','semple','missing:command','sample:nope','sa','completion','h','l','_co','_complete'] as $name) {
    $found=null; $error=null;
    try { $found=$application->find($name)->getName(); }
    catch (\Symfony\Component\Console\Exception\CommandNotFoundException $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage(),'alternatives'=>$failure->getAlternatives()]; }
    $findAudit[]=['input'=>$name,'name'=>$found,'error'=>$error];
}
$aliasStatus=$application->call('sample:alias',['name'=>'bound']); $application->output();
$aliasExecution=['status'=>$aliasStatus,'arguments'=>$sample->seenInput];
restore_error_handler();
file_put_contents($argv[2],json_encode(['reference'=>'Production application construction, registrations, global definitions/negatable bindings and StringInput raw tokenization are observed. Eight actual application calls execute original missing-input fixtures; real buffered help calls capture named/structured/string equivalence and destructive fetch. Source discovery runs in the separate unchanged fourteen-method native suite. The launcher is fixed to php artisan for portable help observations. CLR application implementation remains in progress.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite console-application','integrationMethods'=>$methods,'defaults'=>$defaults,'registrations'=>$cases,'globalBindings'=>$bindings,'negatablePolicies'=>$policies,'tokenization'=>$tokenization,'promptExecutions'=>$prompts,'helpExecutions'=>$help,'descriptorHelpExecutions'=>$descriptorHelp,'listExecutions'=>$listExecutions,'completionScripts'=>$completionScripts,'completionInputs'=>$completionInputs,'completionExecutions'=>$completionExecutions,'asciiObservations'=>$asciiObservations,'helpAudit'=>$helpAudit,'findAudit'=>$findAudit,'aliasExecution'=>$aliasExecution,'helpFailureSequence'=>$helpFailureSequence],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
