<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-configures-prompts'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned select source changed: '.$file);
if (hash_file('sha256',$argv[1].'/ConfiguresPromptsTest.php')!==$spec['files']['tests/Console/ConfiguresPromptsTest.php']) throw new RuntimeException('Original prompt test changed.');
require $argv[1].'/ConfiguresPromptsTest.php';
function originalArguments(Closure $prompt): array {
    $reflection=new ReflectionFunction($prompt); $lines=file($reflection->getFileName());
    $tokens=PhpToken::tokenize('<?php '.implode('',array_slice($lines,$reflection->getStartLine()-1,$reflection->getEndLine()-$reflection->getStartLine()+1)));
    $start=null; foreach ($tokens as $index=>$token) if ($token->id===T_STRING && in_array($token->text,['select','multiselect'],true)) { $start=$index; break; }
    if ($start===null) throw new RuntimeException('Original prompt closure has no select call.');
    $depth=0; $arguments='';
    for ($index=$start+1;$index<count($tokens);$index++) {
        $token=$tokens[$index]; if ($token->text==='(') { if (++$depth===1) continue; }
        if ($token->text===')' && --$depth===0) break;
        $arguments.=$token->text;
    }
    // These pinned provider expressions contain only literal arguments; retain their original options/defaults.
    $arguments=preg_replace('/\brequired\s*:/',"'required'=>",$arguments);
    return eval('return ['.$arguments.'];');
}
$class=Illuminate\Tests\Console\ConfiguresPromptsTest::class;
$test=new $class('testSelectFallback'); $invoke=new ReflectionMethod($test,'answer'); $cases=[];
foreach (['select'=>'selectDataProvider','multiple'=>'multiselectDataProvider'] as $mode=>$provider) foreach ($class::$provider() as $name=>[$prompt,$answer,$expected]) {
    $arguments=originalArguments($prompt); $actual=$invoke->invoke($test,$prompt,$answer);
    if ($actual!==$expected) throw new RuntimeException('Original native prompt expectation failed: '.$name);
    $cases[]=compact('mode','name','answer')+['options'=>$arguments[1],'default'=>$arguments[2]??null,'required'=>$arguments['required']??false,'result'=>$actual];
}
class SelectPromptProbe extends Illuminate\Console\Command {
    public $answer;
    public function __construct(private string $mode,private array $options,private $fallback,private bool $required) { parent::__construct(); }
    public function handle() {
        $this->answer=match($this->mode) {
            'multiple'=>Laravel\Prompts\multiselect('Test',$this->options,$this->fallback,required:$this->required),
            'select'=>Laravel\Prompts\select('Test',$this->options,$this->fallback),
            'choice'=>$this->choice('Test',$this->options,$this->fallback),
            'choices'=>$this->choice('Test',$this->options,$this->fallback,null,true),
            'ask'=>$this->ask('Test',$this->fallback),
        };
    }
}
$runtime=[];
foreach (['select','multiple'] as $mode) foreach ([[],['a','b','b'],[1=>'A',2=>'B'],['a'=>'A','b'=>'B'],[0=>'Zero','a'=>'A']] as $options) foreach ($mode==='multiple' ? [[],['a'],[2],['None']] : [null,'0','a','B'] as $fallback) foreach (["","\n","b\n","2\n","bad\n","bad\n2\n","0,1\n","None\n","A\nunused\n","None,A\n","A,None\n"] as $feed) foreach ([false,true] as $interactive) foreach ($mode==='multiple' ? [false,true] : [false] as $required) foreach ($mode==='multiple' && !$required ? [false,true] : [false] as $testing) {
    Laravel\Prompts\Prompt::fallbackWhen(true);
    $command=new SelectPromptProbe($mode,$options,$fallback,$required); $app=new Illuminate\Foundation\Application(__DIR__); if ($testing) $app['env']='testing'; $command->setLaravel($app);
    $input=new Symfony\Component\Console\Input\ArrayInput([]); $input->setInteractive($interactive);
    $stream=fopen('php://memory','r+'); fwrite($stream,$feed); rewind($stream); $input->setStream($stream);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput; $error=null;
    try { $command->run($input,$buffer); } catch (Throwable $e) { $error=$e->getMessage(); }
    $remaining=stream_get_contents($stream); fclose($stream);
    $runtime[]=compact('mode','options','required','feed','interactive','testing','error','remaining')+['default'=>$fallback,'result'=>$command->answer,'finalInteractive'=>$input->isInteractive()];
}
foreach (['ask','choice','choices'] as $mode) foreach ([null,'0','1','bad',' padded '] as $fallback) foreach (["","bad\n","\n","yes\nunused\n"] as $feed) foreach ([false,true] as $interactive) {
    $options=['yes','no']; $required=false;
    $command=new SelectPromptProbe($mode,$options,$fallback,false); $command->setLaravel(new Illuminate\Foundation\Application(__DIR__));
    $input=new Symfony\Component\Console\Input\ArrayInput([]); $input->setInteractive($interactive);
    $stream=fopen('php://memory','r+'); fwrite($stream,$feed); rewind($stream); $input->setStream($stream);
    $error=null; try { $command->run($input,new Symfony\Component\Console\Output\BufferedOutput); } catch (Throwable $e) { $error=$e->getMessage(); }
    $remaining=stream_get_contents($stream); fclose($stream);
    $runtime[]=compact('mode','options','required','feed','interactive','error','remaining')+['default'=>$fallback,'result'=>$command->answer,'finalInteractive'=>$input->isInteractive()];
}
file_put_contents($argv[2],json_encode(['reference'=>'All eighteen original ConfiguresPromptsTest provider closures executed through their original real-command/real-stream answer helper. Literal options/defaults are read from the pinned closure source. Additional real command calls capture keyed/default/None/EOF behavior and existing ask/choice helpers without altering native helper code.','original'=>$cases,'runtime'=>$runtime],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
