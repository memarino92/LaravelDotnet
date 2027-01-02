<?php
namespace Symfony\Component\Console\Helper {
    // Only terminal-mode transport is substituted; the pinned editor, formatter and cursor run unchanged.
    function shell_exec(string $command): ?string {
        $GLOBALS['terminalCommands'][]=$command;
        if($command==='stty -g') return 'fixture-terminal-state';
        if($command==='stty -icanon -echo' || preg_match('/^stty fixture-terminal-state 2>(?:NUL|\/dev\/null) \|\| stty sane$/D',$command)) return null;
        throw new \RuntimeException('Unexpected native terminal command: '.$command);
    }
}
namespace {
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new \ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-terminal-questions'];
if(hash_file('sha256',$argv[1].'/AbstractQuestionHelperTestCase.php')!==$spec['files']['Tests/Helper/AbstractQuestionHelperTestCase.php'] || hash_file('sha256',$argv[1].'/QuestionHelperTest.php')!==$spec['files']['Tests/Helper/QuestionHelperTest.php']) throw new \RuntimeException('Original question helper tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned editor runtime changed: '.$file);
require $argv[1].'/AbstractQuestionHelperTestCase.php';
require $argv[1].'/QuestionHelperTest.php';
use Symfony\Component\Console\Helper\QuestionHelper;
use Symfony\Component\Console\Question\Question;
use Symfony\Component\Console\Question\ChoiceQuestion;
use Symfony\Component\Console\Tests\Helper\QuestionHelperTest;
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
$editor=new \ReflectionMethod(QuestionHelper::class,'autocomplete');
$cases=[];
$capture=static function(string $tape,Question $question,bool $decorated=false,string $provider='values',string $source='supplementary') use(&$cases,$editor): void {
    $stream=fopen('php://memory','r+');fwrite($stream,$tape);rewind($stream);
    $base=$question->getAutocompleterCallback();$values=array_map('strval',$base(''));$calls=[];
    $callback=static function(string $prefix) use($base,&$calls): array {$calls[]=$prefix;return $base($prefix);};
    $output=new Symfony\Component\Console\Output\BufferedOutput(32,$decorated);
    $GLOBALS['terminalCommands']=[];$result=null;$error=null;
    try {$result=$editor->invoke(new QuestionHelper(),$output,$question,$stream,$callback);} catch(Symfony\Component\Console\Exception\MissingInputException $e) {$error=$e->getMessage();}
    if(count($GLOBALS['terminalCommands'])!==3) throw new \RuntimeException('Native editor did not enter and restore terminal mode.');
    $remaining=stream_get_contents($stream);fclose($stream);
    $cases[]=['question'=>$question->getQuestion(),'input'=>$tape,'values'=>$values,'provider'=>$provider,'multiple'=>$question instanceof ChoiceQuestion && $question->isMultiselect(),'hasDefault'=>$question->getDefault()!==null,'decorated'=>$decorated,'source'=>$source,'result'=>$result,'error'=>$error,'calls'=>$calls,'output'=>$output->fetch(),'remaining'=>$remaining];
};
$tape=static function(string $method): string {
    $reflection=new \ReflectionMethod(QuestionHelperTest::class,$method);
    $source=implode('',array_slice(file($reflection->getFileName()),$reflection->getStartLine()-1,$reflection->getEndLine()-$reflection->getStartLine()+1));
    if(!preg_match('/\$inputStream = \$this->getInputStream\(("(?:[^"\\\\]|\\\\.)*"|\x27[^\x27]*\x27)\);/s',$source,$match)) throw new \RuntimeException('Original key tape was not found: '.$method);
    return eval('return '.$match[1].';');
};
$bundles=['AcmeDemoBundle','AsseticBundle','SecurityBundle','FooBundle','F⭐Y'];
$native=[
    'testAskWithAutocomplete'=>(new Question('Bundle','FrameworkBundle'))->setAutocompleterValues($bundles),
    'testAskWithAutocompleteIgnoresParameterizedEscapeSequences'=>(new Question('Bundle','FrameworkBundle'))->setAutocompleterValues(array_slice($bundles,0,4)),
    'testAskWithAutocompleteTrimmable'=>(new Question('Bundle','FrameworkBundle'))->setAutocompleterValues(['AcmeDemoBundle ','AsseticBundle',' SecurityBundle ','FooBundle']),
    'testAskWithAutocompleteWithNonSequentialKeys'=>new ChoiceQuestion('Bundle',[1=>'AcmeDemoBundle',4=>'AsseticBundle']),
    'testAskWithAutocompleteWithExactMatch'=>new ChoiceQuestion('City',['a'=>'berlin','b'=>'copenhagen','c'=>'amsterdam']),
    'testAutocompleteWithSpaceAfterPartialMatch'=>new ChoiceQuestion('Choice',['a test','another choice']),
    'testAutocompleteWithTrailingBackslash'=>(new Question(''))->setAutocompleterValues(['ExampleNamespace\\']),
    'testTraversableMultiselectAutocomplete'=>(new ChoiceQuestion('Bundles',array_slice($bundles,0,4),'0,1'))->setMultiselect(true),
    'testAutocompleteMoveCursorBackwards'=>(new Question('Question?','F⭐Y'))->setAutocompleterValues(['F⭐Y']),
];
$words=static function(string $input): array {$parts=explode(' ',$input);array_pop($parts);$base=$parts?implode(' ',$parts).' ':'';return array_map(static fn($word)=>$base.$word.' ',['Carrot','Creme','Curry','Parsnip','Pie','Potato','Tart']);};
$native['testAskWithAutocompleteCallback']=(new Question('Food'))->setAutocompleterCallback($words);
foreach($native as $method=>$question) {
    $input=$tape($method);
    do {
        $capture($input,$question,false,$method==='testAskWithAutocompleteCallback'?'words':'values',$method);
        $remaining=$cases[array_key_last($cases)]['remaining'];
        $capture($input,$question,true,$method==='testAskWithAutocompleteCallback'?'words':'values',$method);
        if($cases[array_key_last($cases)]['remaining']!==$remaining) throw new \RuntimeException('Decoration changed key consumption.');
        if($remaining===$input) throw new \RuntimeException('Native editor made no progress.');
        $input=$remaining;
    } while($input!=='');
}
foreach(QuestionHelperTest::provideAnswersToQuestionsWithCommasInValues() as [$answer,$expected,$question]) foreach([false,true] as $decorated) $capture($answer,$question,$decorated,source:'provideAnswersToQuestionsWithCommasInValues');
foreach(QuestionHelperTest::getInputs() as [$character]) foreach([false,true] as $decorated) $capture($character."\n",new ChoiceQuestion('Character',['$'=>'1 byte character','¢'=>'2 bytes character','€'=>'3 bytes character','𐍈'=>'4 bytes character']),$decorated,source:'getInputs');
foreach([false,true] as $decorated) foreach([null,'fallback'] as $default) foreach(['',"\n","a\n","a\t\n","\033[A\n","\033[B\n","a\177\177\n","a\033[3~\n","\033[200~pasted\033[201~\n","日本\n","👩‍💻\t\n","Smith, Ja\n","a,b\n","a\r\n","a\033[1;5D\t\n"] as $input) {
    $question=(new Question('Question',$default))->setAutocompleterValues(['apple','apricot','banana','日本語','👩‍💻 test','Smith, John','Smith, Jane']);
    $capture($input,$question,$decorated);
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned QuestionHelper::autocomplete replay; original key tapes and comma provider; terminal-mode commands substituted only.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
}
