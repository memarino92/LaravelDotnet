<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
$console=$manifest['dependencies']['symfony-console'];
if (\Composer\InstalledVersions::getReference('symfony/console') !== $console['commit']) throw new \RuntimeException('Pinned Symfony Console required.');
if (hash_file('sha256',__DIR__.'/reference-framework/vendor/symfony/console/LICENSE') !== $console['files']['LICENSE']) throw new \RuntimeException('Pinned console license changed.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-command'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned native command source changed: '.$file);
require $argv[1].'/CreatesAnsweredOutputStyles.php';
require $argv[1].'/CommandTest.php';
function commandObservation($source,$command) {
    $definition=$command->getDefinition();
    return ['source'=>$source,'name'=>$command->getName(),'aliases'=>$command->getAliases(),'hidden'=>$command->isHidden(),'description'=>$command->getDescription(),'help'=>$command->getHelp(),'usages'=>$command->getUsages(),
        'arguments'=>array_values(array_map(fn($argument)=>['name'=>$argument->getName(),'required'=>$argument->isRequired(),'array'=>$argument->isArray(),'description'=>$argument->getDescription(),'default'=>$argument->getDefault()],$definition->getArguments())),
        'options'=>array_values(array_map(fn($option)=>['name'=>$option->getName(),'shortcut'=>$option->getShortcut(),'acceptValue'=>$option->acceptValue(),'valueRequired'=>$option->isValueRequired(),'valueOptional'=>$option->isValueOptional(),'array'=>$option->isArray(),'negatable'=>$option->isNegatable(),'description'=>$option->getDescription(),'default'=>$option->getDefault()],$definition->getOptions()))];
}
$metadata=[commandObservation('base-command',new \Illuminate\Console\Command)];
foreach (get_declared_classes() as $class) {
    $reflection=new \ReflectionClass($class);
    if (!$reflection->isAnonymous() && $reflection->isSubclassOf(\Illuminate\Console\Command::class) && $reflection->getFileName()===realpath($argv[1].'/CommandTest.php'))
        $metadata[]=commandObservation($reflection->getShortName(),new $class);
}
$source=file_get_contents($argv[1].'/CommandTest.php');
$tokens=\PhpToken::tokenize($source); $method=null; $manual=null;
for ($index=0;$index<count($tokens);$index++) {
    $token=$tokens[$index];
    if ($token->id===T_FUNCTION) {
        $next=$index+1; while ($tokens[$next]->id===T_WHITESPACE) $next++;
        if (str_starts_with($tokens[$next]->text,'test')) $method=$tokens[$next]->text;
    }
    if ($token->id!==T_NEW) continue;
    $next=$index+1; while ($tokens[$next]->id===T_WHITESPACE) $next++;
    if ($tokens[$next]->id!==T_CLASS) continue;
    $expression=''; $depth=0; $opened=false;
    do {
        $part=$tokens[$index++]->text; $expression.=$part;
        if ($part==='{') { $depth++; $opened=true; }
        if ($part==='}') $depth--;
    } while (!$opened || $depth>0);
    $index--;
    $command=eval('namespace LaravelDotnetReference; use Illuminate\\Console\\Command; use Symfony\\Component\\Console\\Input\\InputArgument; use Symfony\\Component\\Console\\Input\\InputOption; return '.$expression.';');
    $metadata[]=commandObservation($method,$command);
    if ($method==='testGettingCommandArgumentsAndOptionsByClass') $manual=$command;
}
if (!$manual) throw new \RuntimeException('The original manual-definition command was not captured.');
$bindings=[];
foreach ([['first','--option-two'],['first','--option-two='],['first','-tvalue'],['first','--option-two','--option-one=value'],['first','--option-two','-2'],['first','--option-two=-2']] as $arguments) {
    try {
        $input=new \Symfony\Component\Console\Input\ArgvInput(['artisan',...$arguments],$manual->getDefinition());
        $bindings[]=['tokens'=>$arguments,'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),'error'=>null];
    } catch (\RuntimeException $error) { $bindings[]=['tokens'=>$arguments,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
$choices=[];
foreach ([
    [['yes','no'],'yes',false], [['yes','no'],'0',false], [['yes','no'],'1',false], [['yes','no'],'01',false],
    [['yes','no'],' yes ',false], [['yes','no'],"\u{00a0}yes\u{00a0}",false], [['yes','no'],'missing',false],
    [['a','b','c'],'a,b',true], [['a','b','c'],'0,2',true], [['a','b','c'],'2, 0,2',true],
    [['a','b'],'a,',true], [['a','b'],',a',true], [['a','b'],'a,,b',true], [['a','b'],'',true],
    [['same','same'],'same',false], [['same','same'],'1',false], [['1','0'],'0',false],
    [['a','b'],'-1',false], [['a','b'],'a,b',false], [['','b'],' ',false]
] as [$values,$answer,$multiple]) {
    try {
        $question=new \Symfony\Component\Console\Question\ChoiceQuestion('Choose',$values);
        $question->setMultiselect($multiple); $validator=$question->getValidator();
        $choices[]=['choices'=>$values,'answer'=>$answer,'multiple'=>$multiple,'result'=>$validator($answer),'error'=>null];
    } catch (\InvalidArgumentException $error) { $choices[]=['choices'=>$values,'answer'=>$answer,'multiple'=>$multiple,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
preg_match_all('/public function (test\w+)\(/',$source,$inventory);
$defaults=[];
foreach ([
    ['kind'=>'argument','default'=>false], ['kind'=>'argument','required'=>true,'default'=>'bad'],
    ['kind'=>'argument','array'=>true,'default'=>['first',2,false]], ['kind'=>'argument','array'=>true,'default'=>'scalar'],
    ['kind'=>'option','default'=>false], ['kind'=>'option','array'=>true],
    ['kind'=>'option','array'=>true,'acceptsValue'=>true,'default'=>'scalar'],
    ['kind'=>'option','valueRequired'=>true,'default'=>'fallback'],
    ['kind'=>'option','name'=>'--native','shortcut'=>'-q|--v','acceptsValue'=>true],
    ['kind'=>'option','name'=>'0'], ['kind'=>'option','shortcut'=>'--'],
    ['kind'=>'argument','array'=>true,'default'=>['named'=>2]],
] as $values) {
    $values=array_merge(['name'=>'field','shortcut'=>null,'required'=>false,'array'=>false,'acceptsValue'=>false,'valueRequired'=>false,'default'=>null],$values);
    try {
        if ($values['kind']==='argument') $definition=new \Symfony\Component\Console\Input\InputArgument($values['name'],($values['required'] ? 1 : 2)|($values['array'] ? 4 : 0),'',$values['default']);
        else $definition=new \Symfony\Component\Console\Input\InputOption($values['name'],$values['shortcut'],($values['valueRequired'] ? 2 : ($values['acceptsValue'] ? 4 : 1))|($values['array'] ? 8 : 0),'',$values['default']);
        $defaults[]=['input'=>$values,'name'=>$definition->getName(),'default'=>$definition->getDefault(),'shortcut'=>$values['kind']==='option' ? $definition->getShortcut() : null,'error'=>null];
    } catch (\LogicException $error) { $defaults[]=['input'=>$values,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
$prompts=[];
foreach ([
    ['yes\n',null,null,false], ['yes,no\n',null,null,true], ['wrong\n1\n',null,null,false],
    ['\n','0',null,false], ['', '1',null,false], ['',null,null,false],
    ['wrong\n',null,1,false], ['yes\n',null,0,false], ['wrong\n',null,2,false],
    ['\n','no',null,false], [' \n','0',null,false],
] as [$answer,$fallback,$attempts,$multiple]) {
    $answer=str_replace('\\n',"\n",$answer);
    $stream=fopen('php://memory','w+'); fwrite($stream,$answer); rewind($stream);
    try {
        $input=new \Symfony\Component\Console\Input\ArrayInput([]); $input->setStream($stream);
        $output=new \Symfony\Component\Console\Output\BufferedOutput;
        $command=new \Illuminate\Console\Command; $command->setOutput(new \Illuminate\Console\OutputStyle($input,$output));
        $result=$command->choice('Choose',['yes','no'],$fallback,$attempts,$multiple);
        $prompts[]=['input'=>$answer,'fallback'=>$fallback,'attempts'=>$attempts,'multiple'=>$multiple,'result'=>$result,'error'=>null];
    } catch (\LogicException|\RuntimeException $error) { $prompts[]=['input'=>$answer,'fallback'=>$fallback,'attempts'=>$attempts,'multiple'=>$multiple,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
    finally { fclose($stream); }
}
$output=new \Symfony\Component\Console\Output\BufferedOutput;
$command=new \Illuminate\Console\Command; $command->setOutput(new \Illuminate\Console\OutputStyle(new \Symfony\Component\Console\Input\ArrayInput([]),$output)); $command->info('foo');
$plainInfo=str_replace("\r\n","\n",$output->fetch());
$structuredSignature='sample {first} {second?} {rest?*} {--f|force} {--q|queue=default} {--tag=*one,two}';
[, $arguments,$options]=\Illuminate\Console\Parser::parse($structuredSignature);
$structuredDefinition=new \Symfony\Component\Console\Input\InputDefinition([...$arguments,...$options]);
[, $arguments,$options]=\Illuminate\Console\Parser::parse('sample {2} {--2=default}');
$numericDefinition=new \Symfony\Component\Console\Input\InputDefinition([...$arguments,...$options]);
$structured=[];
foreach ([
    ['false-flag','base',['first'=>'named','--force'=>false]], ['null-flag','base',['first'=>'x','--force'=>null]],
    ['string-flag','base',['first'=>'x','--force'=>'kept']], ['null-required-argument','base',['first'=>null]],
    ['typed-values','base',['first'=>false,'--queue'=>12,'--tag'=>['a','b']]],
    ['array-option-scalar','base',['first'=>'x','--tag'=>'scalar']], ['short-option','base',['first'=>'x','-q'=>'bulk']],
    ['short-cluster-is-not-shortcut','base',['first'=>'x','-fq'=>'bulk']], ['positional-array','base',['a','b','c','d']],
    ['mixed-argument-keys','base',['second'=>'named',0=>'first',1=>'last']], ['negative-positional-key','base',[-1=>'first']],
    ['append-after-named-array','base',['first'=>'x','second'=>'y','rest'=>[5=>'named'],0=>'last']],
    ['stop-key','base',['first'=>'x','--'=>null,'unknown'=>'ignored']], ['separator-value','base',['--','x','--force'=>true]],
    ['unknown-argument','base',['first'=>'x','unknown'=>'x']], ['unknown-option','base',['first'=>'x','--bad'=>true]],
    ['alias-last-wins','base',['first'=>'x','--queue'=>'first','-q'=>'last']],
    ['required-option-null','manual',['argument-one'=>'x','--option-two'=>null]],
    ['filled-positional-key-ignored','manual',['argument-one'=>'a','argument-two'=>'b','argument-three'=>'c',0=>'extra']],
    ['unknown-positional-key','manual',['argument-one'=>'a','argument-two'=>'b','argument-three'=>'c',5=>'extra']],
    ['numeric-argument-name','numeric',[2=>'value','--2'=>'option']], ['missing-required','base',[]],
] as [$label,$kind,$parameters]) {
    $definition=match($kind) {'manual'=>$manual->getDefinition(),'numeric'=>$numericDefinition,default=>$structuredDefinition};
    try {
        $input=new \Symfony\Component\Console\Input\ArrayInput($parameters,$definition);
        $reads=[];
        foreach ($definition->getArguments() as $argument) $reads[]=['kind'=>'argument','key'=>$argument->getName(),'exists'=>$input->hasArgument($argument->getName()),'value'=>$input->getArgument($argument->getName())];
        foreach ($definition->getOptions() as $option) $reads[]=['kind'=>'option','key'=>$option->getName(),'exists'=>$input->hasOption($option->getName()),'value'=>$input->getOption($option->getName())];
        $structured[]=['source'=>$label,'definition'=>$kind,'input'=>$parameters,'arguments'=>$input->getArguments(),'options'=>$input->getOptions(),'reads'=>$reads,'error'=>null];
    } catch (\LogicException|\RuntimeException $error) { $structured[]=['source'=>$label,'definition'=>$kind,'input'=>$parameters,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]]; }
}
file_put_contents($argv[2],json_encode(['reference'=>'Production command metadata uses the base command and every named/anonymous command fixture extracted from the original source. Six genuine Symfony argv bindings exercise its manual required-value option; twenty genuine choice validators capture selection/ambiguity policies. Twelve production definition constructors capture mixed/associative defaults, normalization and invalid modes. Eleven actual Command/OutputStyle questions consume owned pre-fed streams to observe retries, defaults, EOF and attempt limits. Plain info output uses a real buffered OutputStyle, with platform line endings normalized. Twenty-two production ArrayInput bindings preserve structured values and positional/named semantics. Handler execution is verified separately by the full native runner, which executes all sixteen original methods unchanged.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite console-command','integrationMethods'=>$inventory[1],'metadata'=>$metadata,'manualBindings'=>$bindings,'choices'=>$choices,'definitionDefaults'=>$defaults,'prompts'=>$prompts,'plainInfo'=>$plainInfo,'structuredSignature'=>$structuredSignature,'structuredInputs'=>$structured],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
